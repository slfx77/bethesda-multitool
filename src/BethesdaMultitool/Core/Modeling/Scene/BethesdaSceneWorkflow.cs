using System.Globalization;
using BethesdaMultitool.Core.Formats.Travels.OblivionPsp;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Modeling.Scene.Arena;
using BethesdaMultitool.Core.Modeling.Scene.Battlespire;
using BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;
using BethesdaMultitool.Core.Modeling.Scene.Daggerfall;
using BethesdaMultitool.Core.Modeling.Scene.OblivionPsp;
using BethesdaMultitool.Core.Modeling.Scene.Redguard;
using BethesdaMultitool.Core.Modeling.Scene.Travels;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.Media.Processing.Models;

namespace BethesdaMultitool.Core.Modeling.Scene;

/// <summary>
///     Composes BMT's scene readers (<see cref="BethesdaSceneRegistration" />) with the same Shared inspection and
///     conversion operations, writers and memory gate <c>mesh</c> uses (cut-2 SCENE-3D plan, slice S0; design section 3.8:
///     "Same planner, skip rules, exit codes and writers as mesh"). It owns every input and companion source it opens
///     until the operation and any returned unretired handles are finished.
/// </summary>
/// <remarks>
///     <para>
///         The scene shell reuses Shared's model operations over its own source-reader registry, as the Shadowkey zone
///         already reaches them through <c>mesh</c>. This is the adopted S0 ownership decision: BMT owns the thin shell
///         and format readers, and no duplicate Shared SceneInfo or SceneConvert operation is introduced.
///     </para>
///     <para>
///         Inputs: a level file (its folder is the source), a container (<see cref="BethesdaModelWorkflow.IsArchive" />:
///         <c>.bsa</c>, <c>.ba2</c>, an XnGine <c>.bs6</c> or a Redguard <c>.rob</c> by content) with <c>--entry</c> or,
///         for conversion, <c>--all</c> (design section 3.3: "A container input requires -e or --all, as scene does"),
///         or for conversion a directory batch (where two files sharing a stem, such as a Brotherhood of Steel level
///         file and its clump, keep their whole file names in their outputs: <see cref="SceneDirectoryOutputNames" />).
///         Misusing <c>--entry</c> or <c>--all</c> is a <see cref="SceneUsageException" /> (exit 2). Since slice S3 a Daggerfall MAPS.BSA (recognized by its directory)
///         opens as a container of whole dungeons (<see cref="DaggerfallDungeonSource" />, entries
///         <c>&lt;region&gt;/&lt;dungeon&gt;</c>) instead of its own region tables (<see cref="OpenContainer" />). Since slice
///         S4 of the BoS level plan a disc image (<see cref="SceneDiscImage" />: a <c>.iso</c> with the ISO 9660 descriptor
///         or a <c>.chd</c>) is a container too, with <c>--entry</c> only (<see cref="DiscImageNeedsEntry" />), its entries
///         bounded by the level file's 1 MiB (<see cref="BosLevelSceneFormat.MaximumSourceBytes" />). Since psp-zone-export
///         an Oblivion PSP pack opens as a container of zones (<see cref="OblivionPspZoneSource" />) from three inputs: a
///         <c>GR.ARC</c> file (by content), an extracted UMD build folder with <c>--entry</c> or <c>--all</c>
///         (<see cref="IsZoneInstallDirectory" />; without a selection a directory stays the file batch), and a UMD image,
///         which takes <c>--all</c> too, so the disc image refusal of <c>--all</c> applies to the other images only.
///         Since travels-export a Stormhold or Dawnstar install opens as a container of maps
///         (<see cref="TravelsDungeonSource" />, entries <c>travels/dungeon/&lt;n&gt;</c>): its MIDlet JAR, by its
///         install markers, or the folder it was unpacked into with <c>--entry</c> or <c>--all</c>
///         (<see cref="IsContainerDirectory" />).
///     </para>
///     <para>
///         Companions: always the classic ones (<see cref="ClassicModelCompanions" />) over the given data roots, else the
///         classic install the input sits in and the input's own folder: every scene reader planned in cut 2 is a classic
///         one (S1 to S5) or resolves its own siblings (S6). Since S1 they serve mesh records by name too (3D.BSA, 3D.BS6,
///         loose <c>.3D</c>), since S2 a Redguard map's ROB, loose <c>.3DC</c> and <c>.WLD</c>, and since S3 Daggerfall's
///         ARCH3D records by object id and its dungeon blocks by name (ARCH3D.BSA, BLOCKS.BSA), and since S5 an Arena
///         level's .INF, .IMG and .SET files loose and then in GLOBAL.BSA, with PAL.COL; each companion is bounded per input
///         (<see cref="CompanionEntryBytes" />). Since BoS S4 a Brotherhood of Steel level's clumps resolve first through
///         <see cref="BosLevelSceneCompanionSource" /> (beside the level and above it, on disk or inside the disc image,
///         within 64 MiB), every other name exactly as before (<see cref="BosLevelSceneCompanionSource.Compose" />).
///     </para>
///     <para>
///         Memory: a Battlespire level is estimated by its pre-pass (<see cref="Bs6SceneMemory" />), a Brotherhood of
///         Steel level by its own (<see cref="BosLevelSceneMemory" />, from its clumps' sizes), a Redguard map by
///         its own (<see cref="RedguardSceneMemory" />), a Daggerfall block or dungeon by its own
///         (<see cref="DaggerfallSceneMemory" />, which reads a dungeon's blocks through the operation's companions), an
///         Arena map or wilderness chunk by its own (<see cref="ArenaSceneMemory" />, a bound of the voxel faces its planes
///         can build), any other scene item by its length (the level bound when unknown), the classic companion allowance
///         and the writer workspace.
///     </para>
///     <para>
///         Light (LIT-EXPORT design 2026-11-11, stage 1): a conversion carries the export light choice
///         (<see cref="ClassicExportLight.AppOption" />, <c>game</c> by default or <c>none</c>) and reads through
///         <see cref="BethesdaModelWorkflow.WithUnlitExportRow" />, as <c>mesh convert</c> does; the Arena, Battlespire and
///         Redguard readers light their own documents inside the read, so the writer chosen by <c>--format</c> receives the
///         one lit document. <see cref="InfoAsync" /> reads the source without the choice: an inspection is pixel-free, so
///         no export light can be drawn there, and its report describes the source read, not a written file.
///     </para>
/// </remarks>
public static class BethesdaSceneWorkflow
{
    /// <summary>
    ///     The containers the scene command opens: the model workflow's archives (<see cref="BethesdaModelWorkflow.ArchiveKinds" />)
    ///     and, since slice S4 of the BoS level plan, disc images (<see cref="SceneDiscImage" />).
    /// </summary>
    public const string ContainerKinds = BethesdaModelWorkflow.ArchiveKinds +
                                         ", an Oblivion PSP GR.ARC or extracted build folder, a Stormhold or Dawnstar " +
                                         "JAR or the folder it was unpacked into, or " + SceneDiscImage.Kinds;

    /// <summary>The usage error of a container input without <c>--entry</c> on <c>scene info</c>.</summary>
    public const string ContainerNeedsEntry =
        "A container input (" + ContainerKinds + ") needs --entry naming the scene inside it.";

    /// <summary>The usage error of a container input without <c>--entry</c> or <c>--all</c> on <c>scene convert</c>.</summary>
    public const string ContainerNeedsSelection =
        "A container input (" + ContainerKinds +
        ") needs --entry naming one scene inside it, or --all for every scene it holds.";

    /// <summary>The usage error of <c>--entry</c> or <c>--all</c> on an input that is not a container.</summary>
    public const string SelectionNeedsContainer =
        "--entry and --all apply to container inputs only (" + ContainerKinds + ").";

    /// <summary>The usage error of <c>--all</c> on a disc image that is not an Oblivion PSP UMD.</summary>
    public const string DiscImageNeedsEntry =
        "A Brotherhood of Steel disc image input (.iso, .xiso, .chd) needs --entry naming one level file inside it (such as " +
        "DATA/C1/BAR/BAR.DDF); --all is not supported for it, since its entries mostly exceed the scene's 1 MiB " +
        "level-file bound (an Oblivion PSP UMD image takes --all: its zones).";

    /// <summary>The usage error of <c>--entry</c> beside <c>--all</c>.</summary>
    public const string EntryExcludesAll = "--entry and --all exclude each other.";

    /// <summary>The evidence of a scene item no format pre-pass recognizes.</summary>
    private static readonly string GenericEstimateEvidence = string.Create(CultureInfo.InvariantCulture,
        $"Scene item without a format pre-pass: source length ({Bs6SceneFormat.MaximumSourceBytes / (1024 * 1024)} MiB " +
        $"level bound when unknown), the {ClassicModelCompanions.CompanionAllowanceBytes / (1024 * 1024)} MiB classic " +
        $"companion allowance and {BethesdaModelWorkflow.WriterWorkspaceBytes / (1024 * 1024)} MiB of writer workspace.");

    /// <summary>
    ///     Estimates one scene item's memory without a companion resolver (a Daggerfall dungeon is then estimated at every
    ///     enforced maximum); see <see cref="EstimateMemory(ModelInputItem, ModelCompanionResolver, CancellationToken)" />.
    /// </summary>
    /// <param name="item">The planned input.</param>
    /// <param name="cancellationToken">Cancels the bounded pre-admission read and estimate.</param>
    /// <returns>The estimate the Shared memory gate admits against.</returns>
    public static ModelMemoryEstimate EstimateMemory(ModelInputItem item, CancellationToken cancellationToken = default)
    {
        return EstimateMemory(item, null, cancellationToken);
    }

    /// <summary>
    ///     Estimates one scene item's memory: the Oblivion PSP zone estimate when a zone source serves the item
    ///     (<see cref="OblivionPspZoneSceneMemory.TryEstimate" />), the Battlespire pre-pass when the item is a level
    ///     (<see cref="Bs6SceneMemory.TryEstimate" />), the Brotherhood of Steel pre-pass when it is a level file with one
    ///     level record (<see cref="BosLevelSceneMemory.TryEstimate" />), the Redguard pre-pass when it is a map
    ///     (<see cref="RedguardSceneMemory.TryEstimate" />), the Daggerfall pre-pass when it is an RDB block or a dungeon
    ///     record (<see cref="DaggerfallSceneMemory.TryEstimate" />, which fails closed), the Arena pre-pass when it is a
    ///     map or a wilderness chunk (<see cref="ArenaSceneMemory.TryEstimate" />), else its length, the classic companion
    ///     allowance and the writer workspace.
    /// </summary>
    /// <param name="item">The planned input.</param>
    /// <param name="companions">
    ///     The operation's companion resolver, through which a dungeon's blocks are counted and a Brotherhood of Steel
    ///     level's clumps are sized; null estimates both at every enforced maximum.
    /// </param>
    /// <param name="cancellationToken">Cancels the bounded pre-admission read and estimate.</param>
    /// <returns>The estimate the Shared memory gate admits against.</returns>
    public static ModelMemoryEstimate EstimateMemory(ModelInputItem item, ModelCompanionResolver? companions,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (OblivionPspZoneSceneMemory.TryEstimate(item, out var zone, cancellationToken) && zone is not null)
        {
            return zone;
        }

        if (Bs6SceneMemory.TryEstimate(item, out var estimate, cancellationToken) && estimate is not null)
        {
            return estimate;
        }

        if (BosLevelSceneMemory.TryEstimate(item, out var level, companions, cancellationToken) && level is not null)
        {
            return level;
        }

        if (RedguardSceneMemory.TryEstimate(item, out var map, cancellationToken) && map is not null)
        {
            return map;
        }

        if (DaggerfallSceneMemory.TryEstimate(item, out var daggerfall, companions, cancellationToken) &&
            daggerfall is not null)
        {
            return daggerfall;
        }

        if (ArenaSceneMemory.TryEstimate(item, out var arena, cancellationToken) && arena is not null)
        {
            return arena;
        }

        return new ModelMemoryEstimate(item.Source.Entry.Length ?? Bs6SceneFormat.MaximumSourceBytes,
            ClassicModelCompanions.CompanionAllowanceBytes + BethesdaModelWorkflow.WriterWorkspaceBytes,
            GenericEstimateEvidence);
    }

    /// <summary>Inspects one scene: a level file, or one container entry.</summary>
    /// <remarks>
    ///     Oblivion PSP zones and Stormhold or Dawnstar maps decode their pictures and resolve writer fidelity under the
    ///     memory gate without writing output. Other scene sources retain pixel-free inspection.
    /// </remarks>
    /// <param name="input">
    ///     The scene file or container, or an Oblivion PSP build folder (a zone container) or the folder a Stormhold or
    ///     Dawnstar JAR was unpacked into (a map container).
    /// </param>
    /// <param name="entry">The container entry; required for a container, refused for a file.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="dataRoots">Data folders companions resolve from, earlier first; null or empty infers them.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission, reading and writer planning.</param>
    /// <param name="readers">The reader registry; null uses <see cref="BethesdaSceneRegistration.CreateReaders" />.</param>
    /// <returns>The Shared inspection result, with any unretired handles already retired.</returns>
    /// <exception cref="SceneUsageException">A container without <c>--entry</c>, or <c>--entry</c> on a file.</exception>
    /// <exception cref="FileNotFoundException">
    ///     The input is neither an existing file nor an Oblivion PSP build folder nor a Stormhold or Dawnstar folder, or
    ///     the container has no such entry.
    /// </exception>
    public static async Task<ModelInfoResult> InfoAsync(string input, string? entry, string? game,
        IReadOnlyList<string>? dataRoots = null, ModelMemoryGate? memory = null,
        CancellationToken cancellationToken = default, ModelSourceRegistry? readers = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        var full = Path.GetFullPath(input);
        var zoneFolder = IsContainerDirectory(full);
        if (!File.Exists(full) && !zoneFolder)
        {
            throw new FileNotFoundException(
                "The scene input must be an existing file, or an Oblivion PSP build folder or a Stormhold or Dawnstar " +
                "folder with --entry.", full);
        }

        var container = zoneFolder || IsContainer(full);
        if (container && string.IsNullOrWhiteSpace(entry))
        {
            throw new SceneUsageException(ContainerNeedsEntry);
        }

        if (!container && entry is not null)
        {
            throw new SceneUsageException(SelectionNeedsContainer);
        }

        await using var opened = await OpenSingleAsync(full, entry, cancellationToken)
            .ConfigureAwait(false);
        var install = ClassicModelInstall.Detect(full);
        await using var companions = OpenCompanions(full, dataRoots, install, game);
        await using var levels = OpenLevelCompanions(dataRoots);
        var resolver = BosLevelSceneCompanionSource.Compose(levels, companions);
        var request = new ModelInfoRequest(opened.Item, _ => BethesdaSceneRegistration.CreateCache(),
            item => EstimateMemory(item, resolver, cancellationToken),
            appOptions: BethesdaModelWorkflow.CreateAppOptions(game, classicInstall: install),
            companionResolver: resolver,
            // The PSP and Travels view-document readers decode pictures; use the explicit preparation route, not
            // pixel-free admission.
            resolveFidelity: opened.Item.Source.Source is OblivionPspZoneSource or TravelsDungeonSource);
        var result = await new ModelInfoOperation(readers ?? BethesdaSceneRegistration.CreateReaders(),
                BethesdaModelWorkflow.CreateWriters(), memory ?? ModelProcessMemoryObserver.CreateGate())
            .ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        await RetireAsync(result.UnretiredInput, result.UnretiredCache).ConfigureAwait(false);
        return result;
    }

    /// <summary>Converts a scene file, a directory of scenes, or container entries through the Shared operation.</summary>
    /// <param name="input">A scene file, a directory, or a container.</param>
    /// <param name="entry">For a container, one entry path.</param>
    /// <param name="all">For a container, every entry a scene reader recognizes.</param>
    /// <param name="output">A destination directory, or an exact file name for a standalone scene file.</param>
    /// <param name="options">The Shared writer, scale, overwrite and layer options.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="dataRoots">Data folders companions resolve from, earlier first; null or empty infers them.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels planning, reading, writing and external execution.</param>
    /// <param name="toolSettings">The shared external-tool settings, or null for the default per-user store.</param>
    /// <param name="readers">
    ///     The reader registry; null uses <see cref="BethesdaSceneRegistration.CreateReaders" />. Either way it is read
    ///     through <see cref="BethesdaModelWorkflow.WithUnlitExportRow" />.
    /// </param>
    /// <param name="gameLight">
    ///     The export light choice (<c>--light</c>): true (<c>game</c>, the default) draws an Arena, Battlespire or Redguard
    ///     scene with the game's light, false (<c>none</c>) with the plain unlit colors and the "unlit export requested"
    ///     row. Every other format reads as before either way.
    /// </param>
    /// <returns>The Shared per-item results; returned handles are retired before the sources close.</returns>
    /// <exception cref="SceneUsageException">The selection does not fit the input (see the type remarks).</exception>
    /// <exception cref="FileNotFoundException">The input does not exist.</exception>
    public static async Task<ModelConvertResult> ConvertAsync(string input, string? entry, bool all, string output,
        ModelConvertOptions options, string? game, IReadOnlyList<string>? dataRoots = null,
        ModelMemoryGate? memory = null, CancellationToken cancellationToken = default,
        ExternalToolSettings? toolSettings = null, ModelSourceRegistry? readers = null, bool gameLight = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentNullException.ThrowIfNull(options);
        if (entry is not null && all)
        {
            throw new SceneUsageException(EntryExcludesAll);
        }

        var full = Path.GetFullPath(input);
        IAssetSource source;
        IAsyncEnumerable<ModelInputItem> inputs;
        var zoneFolder = (entry is not null || all) && IsContainerDirectory(full);
        if (Directory.Exists(full) && !zoneFolder)
        {
            if (entry is not null || all)
            {
                throw new SceneUsageException(SelectionNeedsContainer);
            }

            source = new FolderAssetSource(full);
            inputs = SceneDirectoryOutputNames.DisambiguateAsync(
                ModelInputExpansion.DirectoryAsync(source, full, cancellationToken: cancellationToken), options.Format,
                cancellationToken);
        }
        else if (!zoneFolder && !File.Exists(full))
        {
            throw new FileNotFoundException("The scene input must be an existing file or directory.", full);
        }
        else if (zoneFolder || IsContainer(full))
        {
            if (entry is null && !all)
            {
                throw new SceneUsageException(ContainerNeedsSelection);
            }

            var wanted = entry is null ? null : AssetPath.Normalize(entry.Replace('\\', '/'));
            var archive = OpenContainer(full);
            if (wanted is not null && archive is TravelsDungeonSource maps)
            {
                try
                {
                    await maps.RequireEntryAsync(wanted, cancellationToken).ConfigureAwait(false);
                }
                catch
                {
                    await archive.DisposeAsync().ConfigureAwait(false);
                    throw;
                }
            }

            if (all && archive is SceneArchiveSource && SceneDiscImage.IsDiscImage(full))
            {
                await archive.DisposeAsync().ConfigureAwait(false);
                throw new SceneUsageException(DiscImageNeedsEntry);
            }

            source = archive;
            inputs = ModelInputExpansion.ContainerAsync(archive, full,
                wanted is null ? null : candidate => archive.PathComparer.Equals(candidate.Reference.Path, wanted),
                explicitlyNamed: wanted is not null, cancellationToken: cancellationToken);
        }
        else
        {
            if (entry is not null || all)
            {
                throw new SceneUsageException(SelectionNeedsContainer);
            }

            var opened = await BethesdaModelWorkflow.OpenSingleAsync(full, null, cancellationToken).ConfigureAwait(false);
            source = opened.Source;
            inputs = Single(opened.Item);
        }

        await using (source.ConfigureAwait(false))
        {
            var install = ClassicModelInstall.Detect(full);
            await using var companions = OpenCompanions(full, dataRoots, install, game);
            await using var levels = OpenLevelCompanions(dataRoots);
            var resolver = BosLevelSceneCompanionSource.Compose(levels, companions);
            var request = new ModelConvertRequest(
                await ModelInputExpansion.CreateRequestAsync(inputs, output, options, cancellationToken: cancellationToken)
                    .ConfigureAwait(false),
                _ => BethesdaSceneRegistration.CreateCache(),
                item => EstimateMemory(item, resolver, cancellationToken),
                appOptions: BethesdaModelWorkflow.WithExportLight(
                    BethesdaModelWorkflow.CreateAppOptions(game, classicInstall: install),
                    gameLight ? ClassicExportLightMode.Game : ClassicExportLightMode.None),
                companionResolver: resolver);
            var writers = BethesdaModelWorkflow.CreateWriters(toolSettings);
            var registry = BethesdaModelWorkflow.WithUnlitExportRow(readers ?? BethesdaSceneRegistration.CreateReaders());
            var result = await new ModelConvertOperation(
                    new ModelOutputPlanner(registry, writers), writers,
                    memory ?? ModelProcessMemoryObserver.CreateGate())
                .ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
            await BethesdaModelWorkflow.RetireReturnedResourcesAsync(result).ConfigureAwait(false);
            return result;
        }
    }

    /// <summary>
    ///     The <c>dimension:</c> value of a completed inspection: the dimension rule (<see cref="SceneDimension" />) of the
    ///     registered reader whose format id the document carries, or <see cref="SceneDimension.NotDeclared" />.
    /// </summary>
    /// <param name="result">The inspection result.</param>
    /// <param name="readers">The registry the inspection used; null uses <see cref="BethesdaSceneRegistration.CreateReaders" />.</param>
    /// <returns>The value, or null when the inspection read no document.</returns>
    public static string? DescribeDimension(ModelInfoResult result, ModelSourceRegistry? readers = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        if (result.Document is not { } document)
        {
            return null;
        }

        foreach (var registration in (readers ?? BethesdaSceneRegistration.CreateReaders()).Registrations)
        {
            if (string.Equals(registration.FormatId, document.Format, StringComparison.Ordinal))
            {
                return SceneDimension.Describe((registration.Reader as IModelSourceFormatMetadataProvider)?.FormatMetadata);
            }
        }

        return SceneDimension.NotDeclared;
    }

    /// <summary>
    ///     Opens the classic companions for a scene input: over the explicit data roots, else the detected install root
    ///     followed by the input's own folder (a directory input is its own folder), each companion bounded by
    ///     <see cref="CompanionEntryBytes" />.
    /// </summary>
    /// <param name="fullPath">The input's full path.</param>
    /// <param name="dataRoots">Explicit data roots, or null or empty to infer.</param>
    /// <param name="install">The classic install the input sits in, or null.</param>
    /// <param name="game">The <c>--game</c> value, or null.</param>
    /// <returns>The companion source the caller owns and disposes.</returns>
    /// <exception cref="DirectoryNotFoundException">An explicit data root does not exist.</exception>
    internal static ClassicModelCompanions OpenCompanions(string fullPath, IReadOnlyList<string>? dataRoots,
        ClassicModelInstall? install, string? game = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        var allowance = CompanionEntryBytes(fullPath, install, game);
        if (dataRoots is { Count: > 0 })
        {
            return ClassicModelCompanions.OpenDataRoots(ClassicModelCompanions.ChooseDataRoots(fullPath, dataRoots),
                allowance);
        }

        var roots = new List<string>(2);
        if (install is not null)
        {
            roots.Add(install.Root);
        }

        var own = Directory.Exists(fullPath) ? fullPath : Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(own))
        {
            roots.Add(own);
        }

        return ClassicModelCompanions.OpenDataRoots(roots, allowance);
    }

    /// <summary>
    ///     The per-companion bound of a scene input's companion source: Redguard's
    ///     (<see cref="RedguardSceneMemory.CompanionEntryBytes" />; a map's ROB reaches 3,738,798 bytes and a TEXTURE file
    ///     1,097,216) for a file that opens with the map's <c>RAHD</c> tag (<see cref="RedguardSceneFormat.IsMapFile" />,
    ///     the content the reader's probe admits, never the extension), an input inside a Redguard install, or
    ///     <c>--game redguard</c>; else the Battlespire level's 1 MiB (<see cref="Bs6SceneMemory.MeshCompanionAllowance" />),
    ///     which S1's admission charges and which also bounds every Daggerfall companion (the largest retail one,
    ///     TEXTURE.186, is 983,853 bytes) and every Arena one (since S5: the largest retail .INF is 5,581 bytes, voxel
    ///     texture 24,576 and PAL.COL 776). A directory of maps outside any install keeps the Battlespire bound unless
    ///     <c>--game redguard</c> names the game: one bound serves the whole batch, and raising it for every file of a mixed
    ///     directory would also lift the bound S1 charges a Battlespire level at.
    /// </summary>
    /// <param name="fullPath">The input's full path.</param>
    /// <param name="install">The classic install the input sits in, or null.</param>
    /// <param name="game">The <c>--game</c> value, or null.</param>
    /// <returns>The bound in bytes.</returns>
    internal static long CompanionEntryBytes(string fullPath, ClassicModelInstall? install, string? game)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        var redguard = install is { Game: BethesdaGame.Redguard } ||
                       (File.Exists(fullPath) && RedguardSceneFormat.IsMapFile(fullPath)) ||
                       (game is not null && XnGineGameIdentity.TryParseXnGineGame(game, out var named) &&
                        named == BethesdaGame.Redguard);
        return redguard ? RedguardSceneMemory.CompanionEntryBytes : Bs6SceneMemory.MeshCompanionAllowance;
    }

    /// <summary>
    ///     Opens a container input: an Oblivion PSP pack as its zones (<see cref="OblivionPspZoneSource.TryOpen" />: a
    ///     <c>GR.ARC</c> file, a build folder, or a UMD image holding <c>PSP_GAME/USRDIR/GR.ARC</c>), else a Stormhold or
    ///     Dawnstar install as its maps (<see cref="TravelsDungeonSource.TryOpen" />), else a disc image
    ///     (<see cref="SceneDiscImage" />) as the bounded archive source with the Brotherhood of Steel level file's bound
    ///     (<see cref="BosLevelSceneFormat.MaximumSourceBytes" />), a Daggerfall MAPS.BSA as its dungeons
    ///     (<see cref="DaggerfallDungeonSource.TryOpen" />, recognized by its directory, never by its name), anything else as
    ///     the bounded archive source (<see cref="SceneArchiveSource" />). A disc image is mounted once to look for the pack
    ///     and, when it holds none, once more by the archive source (review R-22; an image that does not mount is left to
    ///     the archive source, which reports it as before).
    /// </summary>
    /// <param name="fullPath">The container's full path.</param>
    /// <returns>The source the caller owns and disposes.</returns>
    /// <exception cref="InvalidDataException">
    ///     The archive is MAPS.BSA but a dungeon table or record is malformed, or a pack passes its probe but does not parse.
    /// </exception>
    internal static IAssetSource OpenContainer(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        if (OblivionPspZoneSource.TryOpen(fullPath) is { } zones)
        {
            return zones;
        }

        if (TravelsDungeonSource.TryOpen(fullPath) is { } maps)
        {
            return maps;
        }

        if (SceneDiscImage.IsDiscImage(fullPath))
        {
            return new SceneArchiveSource(fullPath, BosLevelSceneFormat.MaximumSourceBytes);
        }

        return (IAssetSource?)DaggerfallDungeonSource.TryOpen(fullPath) ?? new SceneArchiveSource(fullPath);
    }

    /// <summary>
    ///     Whether a file is a container the scene command opens: an archive (<see cref="BethesdaModelWorkflow.IsArchive" />),
    ///     since slice S4 of the BoS level plan a disc image (<see cref="SceneDiscImage.IsDiscImage" />), and since
    ///     psp-zone-export an Oblivion PSP <c>GR.ARC</c> pack (<see cref="OblivionPspArchive.TryProbe" />, its content,
    ///     never its name).
    /// </summary>
    /// <param name="fullPath">The file's full path.</param>
    /// <returns>True for a container.</returns>
    internal static bool IsContainer(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        return BethesdaModelWorkflow.IsArchive(fullPath) || SceneDiscImage.IsDiscImage(fullPath) ||
               (File.Exists(fullPath) && OblivionPspArchive.TryProbe(fullPath)) ||
               TravelsDungeonSource.IsInstallFile(fullPath);
    }

    /// <summary>
    ///     Whether a directory is an Oblivion PSP build folder the scene command opens as a zone container: one whose
    ///     <see cref="OblivionPspWorldInstall.FindPack" /> finds a file <see cref="OblivionPspArchive.TryProbe" /> accepts
    ///     (the folder holding <c>PSP_GAME</c>, or <c>PSP_GAME</c> or <c>USRDIR</c> inside it).
    /// </summary>
    /// <param name="fullPath">The directory's full path.</param>
    /// <returns>True for a zone container directory.</returns>
    internal static bool IsZoneInstallDirectory(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        return Directory.Exists(fullPath) && OblivionPspWorldInstall.FindPack(fullPath) is { } pack &&
               OblivionPspArchive.TryProbe(pack);
    }

    /// <summary>
    ///     Whether a directory is a container the scene command opens: an Oblivion PSP build folder
    ///     (<see cref="IsZoneInstallDirectory" />) or, since travels-export, the folder a Stormhold or Dawnstar JAR was
    ///     unpacked into (<see cref="TravelsDungeonSource.IsInstallDirectory" />).
    /// </summary>
    /// <param name="fullPath">The directory's full path.</param>
    /// <returns>True for a container directory.</returns>
    internal static bool IsContainerDirectory(string fullPath)
    {
        return IsZoneInstallDirectory(fullPath) || TravelsDungeonSource.IsInstallDirectory(fullPath);
    }

    /// <summary>
    ///     Opens the Brotherhood of Steel level companions (<see cref="BosLevelSceneCompanionSource" />) over the explicit
    ///     data roots, searched after the level's own directories; none when <paramref name="dataRoots" /> is null or empty.
    /// </summary>
    /// <param name="dataRoots">The explicit data roots, or null.</param>
    /// <returns>The source the caller owns and disposes.</returns>
    internal static BosLevelSceneCompanionSource OpenLevelCompanions(IReadOnlyList<string>? dataRoots)
    {
        return new BosLevelSceneCompanionSource(dataRoots ?? []);
    }

    /// <summary>Yields one already planned item.</summary>
    private static async IAsyncEnumerable<ModelInputItem> Single(ModelInputItem item)
    {
        await Task.CompletedTask.ConfigureAwait(false);
        yield return item;
    }

    /// <summary>Opens one item, bounding archive extraction before Shared's probe opens its source.</summary>
    private static async Task<BethesdaModelWorkflow.OpenedModel> OpenSingleAsync(string full, string? entry,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (entry is null)
        {
            return await BethesdaModelWorkflow.OpenSingleAsync(full, null, cancellationToken).ConfigureAwait(false);
        }

        var wanted = AssetPath.Normalize(entry.Replace('\\', '/'));
        var archive = OpenContainer(full);
        try
        {
            if (archive is TravelsDungeonSource maps)
            {
                await maps.RequireEntryAsync(wanted, cancellationToken).ConfigureAwait(false);
            }

            var directory = wanted.Contains('/', StringComparison.Ordinal) ? wanted[..wanted.LastIndexOf('/')] : null;
            await foreach (var candidate in archive.EnumerateAsync(directory, cancellationToken).ConfigureAwait(false))
            {
                if (archive.PathComparer.Equals(candidate.Reference.Path, wanted))
                {
                    var item = ModelInputItem.ContainerEntry(new ModelSourceItem(archive, candidate), full,
                        candidate.Reference.Path, explicitlyNamed: true);
                    return new BethesdaModelWorkflow.OpenedModel(archive, item);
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
}
