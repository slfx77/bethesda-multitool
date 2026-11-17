using System.Globalization;
using System.Runtime.CompilerServices;
using BethesdaMultitool.Core.AssetBrowse;
using BethesdaMultitool.Core.Formats.Redguard;
using BethesdaMultitool.Core.Formats.Xngine.Bsa;
using BethesdaMultitool.Core.Modeling.Nif;
using BethesdaMultitool.Core.Modeling.OblivionPsp;
using BethesdaMultitool.Core.Modeling.Xngine;
using BethesdaMultitool.Core.Worlds.OblivionPsp;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Catalog;
using Slfx77.Multitool.Core.Models.Export;
using Slfx77.Multitool.Core.Models.Inspection;
using Slfx77.Multitool.Core.Models.Inspection.Dump;
using Slfx77.Multitool.Core.Models.Sources;
using Slfx77.Multitool.Core.Operations;
using Slfx77.Multitool.Core.Settings;
using Slfx77.Multitool.Media.Blender;
using Slfx77.Multitool.Media.Blender.Operations;
using Slfx77.Multitool.Media.Models;
using Slfx77.Multitool.Media.Processing.Models;
using BosClumpBackend = BethesdaMultitool.Core.Formats.Archives.BosClumpBackend;
using XnGineBsaBackend = BethesdaMultitool.Core.Formats.Archives.XnGineBsaBackend;

namespace BethesdaMultitool.Core.Modeling;

/// <summary>
///     Composes BMT's model readers with the Shared inspection, dump, package and conversion operations, the GLB and
///     Blender writers and process memory admission (design section 3; plan section 5). It owns every input source it
///     opens until the operation and any returned unretired handles are finished, and never routes through a legacy
///     exporter.
/// </summary>
/// <remarks>
///     <para>
///         Inputs: a loose model file (its folder is the source), a directory of loose files (conversion only), or an
///         archive with an entry path; an archive without an entry converts every model entry the readers recognize.
///         An archive is a Bethesda <c>.bsa</c> or <c>.ba2</c> by extension (opened by content), and since cut-1c slice 8
///         an XnGine BSA named <c>.bs6</c> (Battlespire's 3D.BS6) or a Redguard <c>.rob</c>, and since slice S8 of the
///         BoS level plan a Fallout: Brotherhood of Steel <c>.clp</c> clump, each recognized by its content probe, so a
///         <c>.bs6</c> level file (DMKA.BS6) falls back to the single-file path (<see cref="IsArchive" />). An
///         Oblivion PSP pack (a <c>GR.ARC</c>, a UMD image, or a build folder when an entry is named) opens as its
///         member models (<see cref="OblivionPspMemberSource" />, probed once per call by
///         <see cref="TryOpenMembers" />), which bind their textures through the pack and so take no companion source.
///     </para>
///     <para>
///         Classic installs (cut-1c plan section 7, slice 8): the install an input sits in is detected once per input
///         (<see cref="ClassicModelInstall.Detect" />). Unless <c>--game</c> was given it becomes the
///         <see cref="BethesdaModelRegistration.ClassicGameOption" /> app option with its evidence, which the XnGine game
///         identity reads and no NIF read ever sees, and the same detection supplies the classic companions' data root.
///     </para>
///     <para>
///         Texture companions (plan section 4, "Resolution"; cut-1c plan section 7, "Companions"): an input the classic
///         XnGine readers take (inside a Daggerfall, Battlespire or Redguard install, an XnGine BSA or ROB by content,
///         or a loose <c>.3D</c>, <c>.3DC</c> or numbered ARCH3D record) gets <see cref="ClassicModelCompanions" /> over
///         the given data roots, else the detected install root and the input's own folder. Every other input keeps the
///         Bethesda rule: the given data roots, else a Data root inferred by walking up from the input to a folder
///         holding <c>textures</c> (an archive input uses the archive's own folder), are mounted as
///         <see cref="BethesdaTextureCompanions" /> (loose files over archives) and handed to the operation as its
///         companion resolver; without a data root the Shared default resolver applies (basenames within the input's
///         own source). The workflow owns that source and disposes it after the operation and every returned handle.
///     </para>
///     <para>
///         Skeletons (cut-1b slice 10): a <c>--skeleton</c> file is opened as a <see cref="BethesdaSkeletonCompanion" />,
///         its full path becomes the <see cref="BethesdaModelRegistration.SkeletonOption" /> app option, and its resolver
///         is composed over the texture resolver, so a <c>.kf</c> read finds exactly that file; without it the reader walks
///         up to the nearest ancestor <c>skeleton.nif</c> through the texture resolver. The workflow owns the companion as
///         it owns the texture source.
///     </para>
///     <para>
///         Debug commands (plan section 5, "Debug commands"): <see cref="ValidateAsync" /> and
///         <see cref="FidelityAsync" /> go through the Shared inspection operation like <see cref="InfoAsync" />;
///         <see cref="DumpAsync" /> goes through the Shared <see cref="ModelDumpOperation" /> (the exact schema-version-1 JSON of
///         <c>docs/model-dump-json.md</c>) and <see cref="PackageAsync" /> through the Shared
///         <see cref="ModelPackageOperation" />, whose package-only preflight
///         (<see cref="ModelBlendWriter.PreflightPackage" />) neither locates nor runs Blender, so no host Blender state
///         can fail it. BMT keeps no read path of its own: the Shared read lifetime is internal to those operations.
///     </para>
///     <para>
///         The classic games' light in exports (LIT-EXPORT design 2026-11-11, stage 1, section 5): a conversion carries the
///         export light choice as the <see cref="Scene.ClassicExportLight.AppOption" /> app option
///         (<see cref="WithExportLight" />; <c>--light game</c>, the default, or <c>--light none</c>), which the Arena,
///         Battlespire, Redguard and Shadowkey readers (<see cref="ClassicLitFormats" />) read: each lowers its own
///         document inside the read, so the one document the read returns is what either writer receives, and a document
///         without programs is never lowered. On <c>none</c> the conversion's registry
///         (<see cref="WithUnlitExportRow" />) puts the "unlit export requested" row first on those formats' documents. The
///         commands that report on what a conversion writes describe the default conversion: <see cref="FidelityAsync" />
///         and <see cref="PackageAsync" /> read with <c>game</c>, as does <see cref="DumpAsync" /> with the Conversion
///         purpose; inspection and validation read the source without the option, as before.
///     </para>
/// </remarks>
public static class BethesdaModelWorkflow
{
    /// <summary>The companion allowance per NIF (or other non-classic) item: encoded textures and DDX relayout buffers (slice 6).</summary>
    public const long CompanionAllowanceBytes = 256L * 1024 * 1024;

    /// <summary>
    ///     The companion allowance per classic XnGine item (cut-1c plan section 7): the 64 MiB the <c>.3D</c> and
    ///     <c>.3DC</c> readers load at most (<see cref="ClassicModelCompanions.CompanionAllowanceBytes" />; the most one
    ///     retail mesh loads is 2,502,121 bytes).
    /// </summary>
    public const long ClassicCompanionAllowanceBytes = ClassicModelCompanions.CompanionAllowanceBytes;

    /// <summary>
    ///     The source bound of a classic XnGine item whose length is unknown (cut-1c plan section 7): the 16 MiB both classic
    ///     readers load at most (<c>XnGineModelFormatMetadata.MaximumSourceBytes</c>, equal to the <c>.3DC</c> reader's).
    ///     Every Battlespire LZSS entry declares no length, because the archive stores only its compressed size.
    /// </summary>
    public const long ClassicUnknownSourceBytes = XnGineModelFormatMetadata.MaximumSourceBytes;

    /// <summary>The writer and preparation workspace reserved per item on top of the source and companions.</summary>
    public const long WriterWorkspaceBytes = 512L * 1024 * 1024;

    /// <summary>The archive kinds the workflow opens, for messages and help text.</summary>
    public const string ArchiveKinds =
        ".bsa, .ba2, an XnGine .bs6, a Redguard .rob or a Brotherhood of Steel .clp";

    /// <summary>
    ///     The Oblivion PSP inputs the workflow opens as a container of member models, for messages and help text.
    ///     <see cref="ArchiveKinds" /> stays as it was: <c>mesh census</c> and the scene command open no member.
    /// </summary>
    internal const string MemberContainerKinds =
        "an Oblivion PSP GR.ARC, its extracted build folder or its UMD image (--entry <member>/<NNNN>.clump|rws)";

    /// <summary>The registered Blender writer format.</summary>
    public const string BlendFormat = "blend";

    /// <summary>
    ///     The Blender writer's option key naming its executable or installation folder for one run (<c>--blender</c>,
    ///     design section 3.3); Shared's writer reads the same key (<c>BlendWriterOptions.BlenderKey</c>).
    /// </summary>
    public const string BlenderOptionKey = "blender";

    /// <summary>
    ///     The Blender writer's option key of the job memory ceiling in GiB (<c>--blender-memory</c>); Shared's
    ///     <c>BlendWriterOptions.MemoryKey</c>.
    /// </summary>
    public const string BlenderMemoryOptionKey = "blender-memory";

    /// <summary>
    ///     The Blender writer's option key of the whole-run deadline in minutes (<c>--blender-timeout</c>); Shared's
    ///     <c>BlendWriterOptions.TimeoutKey</c>.
    /// </summary>
    public const string BlenderTimeoutOptionKey = "blender-timeout";

    /// <summary>The refusal of <c>--entry</c> on an input that is not an archive.</summary>
    private const string EntryNeedsArchive =
        "--entry applies to archive inputs only (" + ArchiveKinds + ", or " + MemberContainerKinds +
        "; a .bs6, .rob or .clp is recognized by its content).";

    /// <summary>The refusal of an Oblivion PSP pack input without <c>--entry</c> where one model is read.</summary>
    private const string MemberNeedsEntry =
        "An Oblivion PSP pack input needs --entry naming <member>/<NNNN>.clump or .rws.";

    /// <summary>
    ///     The persistent-stream allowance of an Oblivion PSP member model: the persistent streams are read one at a
    ///     time, at most 11,167,928 bytes together in the six dated builds (Measured by
    ///     OblivionPspMemberCensusTool), and only their dictionary roots stay, at most 3,157,200 bytes (OblivionPspTextureChain).
    /// </summary>
    private const long MemberPersistentAllowanceBytes = 16L * 1024 * 1024;

    /// <summary>The evidence of a NIF (or other non-classic) item's memory estimate.</summary>
    private const string NifEstimateEvidence =
        "Source length (256 MiB NIF bound when unknown), 256 MiB for encoded texture companions and DDX relayout, " +
        "and 512 MiB of writer and image preparation workspace.";

    /// <summary>The evidence of a classic XnGine item's memory estimate (cut-1c plan section 7).</summary>
    private static readonly string ClassicEstimateEvidence = string.Create(CultureInfo.InvariantCulture,
        $"Classic XnGine source (a .3D or .3DC file or entry, or a numbered ARCH3D record): source length " +
        $"({ClassicUnknownSourceBytes / (1024 * 1024)} MiB XnGine bound when unknown, as for every Battlespire LZSS " +
        $"entry), the {ClassicCompanionAllowanceBytes / (1024 * 1024)} MiB classic companion allowance (TEXTURE.nnn, " +
        $"palettes, WORLD.INI, BSI entries), and {WriterWorkspaceBytes / (1024 * 1024)} MiB of writer and image " +
        $"preparation workspace.");

    /// <summary>The evidence of an Oblivion PSP member model's memory estimate.</summary>
    private static readonly string MemberEstimateEvidence = string.Create(CultureInfo.InvariantCulture,
        $"Oblivion PSP member model: the {OblivionPspMemberCatalog.MaximumEntryBytes / (1024 * 1024)} MiB member bound " +
        $"(the reader holds the whole member and two copies of the served model, and one more member at a time " +
        $"while it names the holders of a missing texture: together under this bound in the six dated builds, whose " +
        $"largest member is 6,363,052 bytes), " +
        $"{MemberPersistentAllowanceBytes / (1024 * 1024)} MiB for the persistent streams' dictionaries, twice the " +
        $"{OblivionPspMemberModel.MaximumDecodedTextureBytes / (1024 * 1024)} MiB texture admission (decoded pixels " +
        $"and their encoded copies), and {WriterWorkspaceBytes / (1024 * 1024)} MiB of writer and image preparation " +
        $"workspace.");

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
    ///     The Blender writer's option bag for one run (design section 3.3: <c>--blender</c>, <c>--blender-memory</c> and
    ///     <c>--blender-timeout</c>): each given value under the Shared writer's key, exactly as typed, and no key for an
    ///     omitted one, so Shared's defaults (<see cref="BlenderWriterDefaults" />) and its discovery apply. Nothing is
    ///     interpreted here; <see cref="ValidateBlenderWriterOptions" /> and the writer's preflight validate the values.
    /// </summary>
    /// <param name="blender">The Blender executable or installation folder, or null for the saved setting and discovery.</param>
    /// <param name="memory">The job memory ceiling in GiB as typed, or null for Shared's default.</param>
    /// <param name="timeout">The whole-run deadline in minutes as typed, or null for Shared's default.</param>
    /// <returns>The bag, empty when no Blender option was given.</returns>
    public static IReadOnlyDictionary<string, string> CreateBlenderWriterOptions(string? blender, string? memory,
        string? timeout)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        if (blender is not null)
        {
            options[BlenderOptionKey] = blender;
        }

        if (memory is not null)
        {
            options[BlenderMemoryOptionKey] = memory;
        }

        if (timeout is not null)
        {
            options[BlenderTimeoutOptionKey] = timeout;
        }

        return options;
    }

    /// <summary>
    ///     Checks a Blender writer option bag by Shared's own rules (a fully qualified <c>blender</c> path; positive decimal
    ///     <c>blender-memory</c> and <c>blender-timeout</c> within Shared's bounds) through the package-only preflight
    ///     (<see cref="ModelBlendWriter.PreflightPackage" />), which reads no file, locates no Blender and starts nothing.
    ///     A selection that is well formed but stale is found only by the full preflight (<see cref="PreflightWriterAsync" />).
    /// </summary>
    /// <param name="options">The option bag.</param>
    /// <returns>The writer's refusal (<see cref="RefusalText" />), or null when the bag is valid.</returns>
    public static string? ValidateBlenderWriterOptions(IReadOnlyDictionary<string, string> options)
    {
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            _ = ModelBlendWriter.PreflightPackage(options);
            return null;
        }
        catch (ArgumentException failure)
        {
            return RefusalText(failure);
        }
    }

    /// <summary>
    ///     A writer's refusal as the user reads it: the exception's message without the parameter-name suffix the runtime
    ///     appends to an <see cref="ArgumentException" /> message (such as " (Parameter 'value')"), which names a Shared
    ///     method parameter rather than anything on the command line.
    /// </summary>
    /// <param name="failure">The writer's exception.</param>
    /// <returns>The message, without that suffix when it ends with it.</returns>
    public static string RefusalText(Exception failure)
    {
        ArgumentNullException.ThrowIfNull(failure);
        if (failure is ArgumentException { ParamName: { Length: > 0 } name })
        {
            var suffix = " (Parameter '" + name + "')";
            if (failure.Message.EndsWith(suffix, StringComparison.Ordinal))
            {
                return failure.Message[..^suffix.Length];
            }
        }

        return failure.Message;
    }

    /// <summary>
    ///     The Blender writer's defaults for the options a run leaves out, as Shared's validated option bag states them
    ///     (<c>blender-memory</c> in GiB and <c>blender-timeout</c> in minutes; the design's 4 and 10), read through the
    ///     package-only preflight, which locates nothing.
    /// </summary>
    /// <returns>The validated defaults, keyed as <see cref="CreateBlenderWriterOptions" /> keys them.</returns>
    public static IReadOnlyDictionary<string, string> BlenderWriterDefaults()
    {
        return ModelBlendWriter.PreflightPackage(new Dictionary<string, string>(StringComparer.Ordinal)).Options;
    }

    /// <summary>
    ///     Runs the selected writer's preflight once before a conversion is planned (design section 3.4: "call the
    ///     writer's Preflight (with --format blend, a missing or too-old Blender is a plan error)"), and returns the
    ///     writer's refusal instead of throwing it: an explicit (<c>--blender</c>) or saved Blender selection that is
    ///     missing, unreadable, not executable, of unknown version or older than the minimum (no fall-through on a bad
    ///     override, design section 3.9), an unreadable settings store, or an option value the writer rejects. Preflight
    ///     reads files and version metadata only and never starts Blender. A Blender that discovery does not find is not
    ///     a refusal here: the Shared planner reports it as the <c>writer-executable-missing</c> plan error.
    /// </summary>
    /// <param name="options">The conversion options, with the writer's option bag.</param>
    /// <param name="toolSettings">The shared external-tool settings, or null for the default per-user store.</param>
    /// <param name="cancellationToken">Cancels the preflight.</param>
    /// <returns>The refusal text (<see cref="RefusalText" />), or null when the writer accepted the run.</returns>
    /// <remarks>
    ///     The Shared planner records a preflight <see cref="ArgumentException" /> as a <c>writer-preflight</c> plan error
    ///     (exit 2), but the Blender writer reports a stale selection as <see cref="InvalidDataException" />, which the
    ///     planner does not catch (Shared <c>ModelOutputPlanner.IsPlanningFailure</c> at 78c4ef42), so without this check
    ///     the run would end in that exception (exit 1) rather than the design's plan error (exit 2, section 3.6).
    /// </remarks>
    public static async Task<string?> PreflightWriterAsync(ModelConvertOptions options,
        ExternalToolSettings? toolSettings = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(options);
        try
        {
            await CreateWriters(toolSettings).PreflightAsync(options, cancellationToken).ConfigureAwait(false);
            return null;
        }
        catch (Exception failure) when (failure is InvalidDataException or ArgumentException)
        {
            return RefusalText(failure);
        }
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

    /// <summary>
    ///     Estimates one item's memory per format (cut-1c plan section 7). The estimate runs before the full read and
    ///     sees only the item, so the format is told by the names the classic readers' inputs carry
    ///     (<see cref="IsClassicModelName" />): a classic XnGine item declares its source length (16 MiB when unknown,
    ///     which is every Battlespire LZSS entry), the 64 MiB classic companion allowance and the writer workspace; every
    ///     other item its source length (the 256 MiB NIF bound when unknown), the 256 MiB NIF companion allowance and the
    ///     writer workspace. An Oblivion PSP member model declares the member bound as its source, since its reader holds
    ///     the whole member, and the persistent-stream allowance, twice its texture admission and the writer workspace
    ///     beyond it.
    /// </summary>
    /// <param name="item">The planned input.</param>
    /// <returns>The estimate the Shared memory gate admits against.</returns>
    public static ModelMemoryEstimate EstimateMemory(ModelInputItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Source.Source is OblivionPspMemberSource)
        {
            return new ModelMemoryEstimate(OblivionPspMemberCatalog.MaximumEntryBytes,
                MemberPersistentAllowanceBytes + 2 * OblivionPspMemberModel.MaximumDecodedTextureBytes +
                WriterWorkspaceBytes, MemberEstimateEvidence);
        }

        if (IsClassicModelName(item.Source.Reference.Path))
        {
            return new ModelMemoryEstimate(item.Source.Entry.Length ?? ClassicUnknownSourceBytes,
                ClassicCompanionAllowanceBytes + WriterWorkspaceBytes, ClassicEstimateEvidence);
        }

        return new ModelMemoryEstimate(item.Source.Entry.Length ?? NifModelReader.MaximumSourceBytes,
            CompanionAllowanceBytes + WriterWorkspaceBytes, NifEstimateEvidence);
    }

    /// <summary>Builds the app options the BMT readers interpret.</summary>
    /// <param name="game">
    ///     The <c>--game</c> value: <c>fnv</c>, <c>fo3</c> or a Gamebryo game name for NIF files; since cut-1c slice 8
    ///     <c>daggerfall</c>, <c>battlespire</c> or <c>redguard</c> for the classic XnGine readers (a NIF read under one
    ///     of those throws, as an XnGine read under a NIF-era name does, because the user asserted a game the file cannot
    ///     belong to); <c>auto</c> or null when not established.
    /// </param>
    /// <param name="gameEvidence">How the game was established, quoted in the unit evidence.</param>
    /// <param name="platform">
    ///     The console a big-endian NIF was shipped for (<c>x360</c> or <c>ps3</c>), or null when not established (the
    ///     reader then assumes X360 and says so).
    /// </param>
    /// <param name="skeleton">
    ///     The skeleton path a <c>.kf</c> binds to (<see cref="BethesdaModelRegistration.SkeletonOption" />), exactly as
    ///     the companion resolver knows it, or null to walk up from the <c>.kf</c>.
    /// </param>
    /// <param name="classicInstall">
    ///     The classic install the input sits in (<see cref="ClassicModelInstall.Detect" />), or null. When no game is
    ///     established it sets <see cref="BethesdaModelRegistration.ClassicGameOption" /> (the game's name) and
    ///     <see cref="BethesdaModelRegistration.ClassicGameEvidenceOption" /> (the root and markers); an established game
    ///     wins and the install is not recorded, because the user's assertion is the identity's first step.
    /// </param>
    /// <returns>The immutable option bag.</returns>
    public static IReadOnlyDictionary<string, string> CreateAppOptions(string? game, string? gameEvidence = null,
        string? platform = null, string? skeleton = null, ClassicModelInstall? classicInstall = null)
    {
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!string.IsNullOrWhiteSpace(game) && !string.Equals(game, "auto", StringComparison.OrdinalIgnoreCase))
        {
            options[BethesdaModelRegistration.GameOption] = game;
            options[BethesdaModelRegistration.GameEvidenceOption] = gameEvidence ?? "--game " + game;
        }
        else if (classicInstall is not null)
        {
            options[BethesdaModelRegistration.ClassicGameOption] = classicInstall.Game.ToString();
            options[BethesdaModelRegistration.ClassicGameEvidenceOption] = classicInstall.Evidence;
        }

        if (!string.IsNullOrWhiteSpace(platform))
        {
            options[BethesdaModelRegistration.PlatformOption] = platform;
        }

        if (!string.IsNullOrWhiteSpace(skeleton))
        {
            options[BethesdaModelRegistration.SkeletonOption] = skeleton;
        }

        return options;
    }

    /// <summary>
    ///     The formats whose conversions take the export light choice (LIT-EXPORT design 2026-11-11, stage 1): the Arena
    ///     map and wilderness chunk, the Battlespire level, the Redguard map and the Shadowkey zone. Their readers draw the
    ///     game's light on <c>game</c> and the plain unlit colors on <c>none</c>; every other reader ignores
    ///     <see cref="Scene.ClassicExportLight.AppOption" />.
    /// </summary>
    internal static readonly IReadOnlyList<string> ClassicLitFormats =
    [
        Scene.Arena.ArenaSceneFormat.MifFormatId, Scene.Arena.ArenaSceneFormat.RmdFormatId,
        Scene.Battlespire.Bs6SceneFormat.FormatId, Scene.Redguard.RedguardSceneFormat.FormatId,
        Shadowkey.ShadowkeyModelFormatMetadata.ZoneFormatId
    ];

    /// <summary>
    ///     A copy of an app option bag with the export light choice under <see cref="Scene.ClassicExportLight.AppOption" />
    ///     (<c>game</c> or <c>none</c>), every other option kept. Only a read whose result a writer receives, or whose
    ///     report describes what a writer would receive, carries it.
    /// </summary>
    /// <param name="appOptions">The bag <see cref="CreateAppOptions" /> built.</param>
    /// <param name="light">The choice.</param>
    /// <returns>The new bag; <paramref name="appOptions" /> is not changed.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The choice is not defined.</exception>
    internal static IReadOnlyDictionary<string, string> WithExportLight(IReadOnlyDictionary<string, string> appOptions,
        Scene.ClassicExportLightMode light)
    {
        ArgumentNullException.ThrowIfNull(appOptions);
        return new Dictionary<string, string>(appOptions, StringComparer.Ordinal)
        {
            [Scene.ClassicExportLight.AppOption] = Scene.ClassicExportLight.OptionValue(light)
        };
    }

    /// <summary>
    ///     The registry a conversion reads through: every reader of a <see cref="ClassicLitFormats" /> format wrapped so
    ///     that a read under <c>none</c> returns the reader's own document with
    ///     <see cref="Scene.ClassicExportLight.NotAppliedRow" /> (<see cref="Scene.ClassicExportLight.UnlitExportReason" />)
    ///     as its FIRST diagnostic (design 5.5: "An unlit export (--light none) writes one row
    ///     material.palette-light-not-applied with the reason 'unlit export requested'"), the coverage unchanged; under
    ///     <c>game</c> or without the option the wrapper returns the reader's result itself (the readers write their own
    ///     light row). Every other reader, the order and the format ids are kept; a registry with no such reader is
    ///     returned as it is.
    /// </summary>
    /// <param name="readers">The registry.</param>
    /// <returns>The wrapped registry, or <paramref name="readers" /> itself.</returns>
    internal static ModelSourceRegistry WithUnlitExportRow(ModelSourceRegistry readers)
    {
        ArgumentNullException.ThrowIfNull(readers);
        if (!readers.Registrations.Any(static registration => IsClassicLitFormat(registration.FormatId)))
        {
            return readers;
        }

        return new ModelSourceRegistry(readers.Registrations.Select(Wrap));

        static IModelSourceReader Wrap(ModelSourceRegistration registration)
        {
            if (!IsClassicLitFormat(registration.FormatId))
            {
                return registration.Reader;
            }

            return registration.Reader is IModelSourceFormatMetadataProvider
                ? new UnlitExportRowMetadataReader(registration.Reader)
                : new UnlitExportRowReader(registration.Reader);
        }
    }

    /// <summary>Whether a format id is one of <see cref="ClassicLitFormats" /> (ordinal).</summary>
    private static bool IsClassicLitFormat(string formatId)
    {
        return ClassicLitFormats.Contains(formatId, StringComparer.Ordinal);
    }

    /// <summary>The inspection request <c>mesh info</c> uses: every registered writer planned with its defaults.</summary>
    /// <param name="item">The planned input; its source stays owned by the caller.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="platform">The console platform of a big-endian input, or null.</param>
    /// <param name="skeleton">The <see cref="BethesdaModelRegistration.SkeletonOption" /> value, or null.</param>
    /// <param name="classicInstall">The classic install the input sits in, or null (<see cref="CreateAppOptions" />).</param>
    /// <param name="resolveFidelity">
    ///     True for an Oblivion PSP member model: its reader decodes rasters while it places the model and
    ///     declares no pixel-free inspection, so the request resolves fidelity, as <c>scene info</c> does for a zone.
    /// </param>
    /// <returns>A pixel-free inspection request, or with <paramref name="resolveFidelity" /> a fidelity-resolving one.</returns>
    public static ModelInfoRequest CreateInspectionRequest(ModelInputItem item, string? game,
        ModelCompanionResolver? resolver = null, string? platform = null, string? skeleton = null,
        ClassicModelInstall? classicInstall = null, bool resolveFidelity = false)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new ModelInfoRequest(item, _ => BethesdaModelRegistration.CreateCache(), EstimateMemory,
            appOptions: CreateAppOptions(game, platform: platform, skeleton: skeleton, classicInstall: classicInstall),
            companionResolver: resolver, resolveFidelity: resolveFidelity);
    }

    /// <summary>
    ///     The request <c>mesh validate</c> uses: the same pixel-free read and structural validation, with no writer
    ///     planned (AWE's pattern).
    /// </summary>
    /// <param name="item">The planned input; its source stays owned by the caller.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="platform">The console platform of a big-endian input, or null.</param>
    /// <param name="skeleton">The <see cref="BethesdaModelRegistration.SkeletonOption" /> value, or null.</param>
    /// <param name="classicInstall">The classic install the input sits in, or null (<see cref="CreateAppOptions" />).</param>
    /// <param name="resolveFidelity">
    ///     True for an Oblivion PSP member model (see <see cref="CreateInspectionRequest" />): the read prepares the source
    ///     as for conversion; no writer is planned either way.
    /// </param>
    /// <returns>An inspection request with an empty writer list.</returns>
    /// <remarks>
    ///     Success validates the normalized document's structure, not that every source byte is supported (coverage says
    ///     that), that encoded pixels decode, or that a writer can preserve the model.
    /// </remarks>
    public static ModelInfoRequest CreateValidationRequest(ModelInputItem item, string? game,
        ModelCompanionResolver? resolver = null, string? platform = null, string? skeleton = null,
        ClassicModelInstall? classicInstall = null, bool resolveFidelity = false)
    {
        ArgumentNullException.ThrowIfNull(item);
        return new ModelInfoRequest(item, _ => BethesdaModelRegistration.CreateCache(), EstimateMemory,
            writers: Array.Empty<ModelConvertOptions>(),
            appOptions: CreateAppOptions(game, platform: platform, skeleton: skeleton, classicInstall: classicInstall),
            companionResolver: resolver, resolveFidelity: resolveFidelity);
    }

    /// <summary>
    ///     The request <c>mesh fidelity</c> uses: one writer, with its plan resolved through the writer's own preparation
    ///     (the read runs with the conversion purpose; no model is written and no tool is started). It reports on what a
    ///     conversion writes, so it reads with the default export light choice (<c>game</c>, <see cref="WithExportLight" />).
    /// </summary>
    /// <param name="item">The planned input; its source stays owned by the caller.</param>
    /// <param name="options">The selected writer and scale.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="platform">The console platform of a big-endian input, or null.</param>
    /// <param name="skeleton">The <see cref="BethesdaModelRegistration.SkeletonOption" /> value, or null.</param>
    /// <param name="classicInstall">The classic install the input sits in, or null (<see cref="CreateAppOptions" />).</param>
    /// <returns>A fidelity-resolving inspection request.</returns>
    public static ModelInfoRequest CreateFidelityRequest(ModelInputItem item, ModelConvertOptions options,
        string? game, ModelCompanionResolver? resolver = null, string? platform = null, string? skeleton = null,
        ClassicModelInstall? classicInstall = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(options);
        return new ModelInfoRequest(item, _ => BethesdaModelRegistration.CreateCache(), EstimateMemory,
            writers: [options],
            appOptions: WithExportLight(
                CreateAppOptions(game, platform: platform, skeleton: skeleton, classicInstall: classicInstall),
                Scene.ClassicExportLightMode.Game),
            companionResolver: resolver, resolveFidelity: true);
    }

    /// <summary>
    ///     The request <c>mesh dump</c> uses (AWE's <c>CreateDumpRequest</c>): the same cache, memory estimate, app options
    ///     and companion resolver as inspection, with the borrowed UTF-8 destination the Shared operation writes the exact
    ///     schema-version-1 document to and never closes. A Conversion-purpose dump states the document a conversion reads,
    ///     so it carries the default export light choice (<c>game</c>, <see cref="WithExportLight" />); an Inspection dump
    ///     reads the source without it.
    /// </summary>
    /// <param name="item">The planned input; its source stays owned by the caller through execution and retirement.</param>
    /// <param name="output">The borrowed writable destination.</param>
    /// <param name="includeNative">
    ///     Whether the reader retains full native payloads and raw bytes (<c>--native</c>); otherwise metadata-only
    ///     native rows. Every retained row is serialized in either mode.
    /// </param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="platform">The console platform of a big-endian input, or null.</param>
    /// <param name="skeleton">The <see cref="BethesdaModelRegistration.SkeletonOption" /> value, or null.</param>
    /// <param name="classicInstall">The classic install the input sits in, or null (<see cref="CreateAppOptions" />).</param>
    /// <param name="purpose">Inspection by default; Conversion permits reader-side image decoding.</param>
    /// <returns>A source dump request with the ordinary source, companion and 512 MiB workspace estimate.</returns>
    /// <exception cref="ArgumentException">The destination is not writable.</exception>
    public static ModelDumpRequest CreateDumpRequest(ModelInputItem item, Stream output, bool includeNative,
        string? game, ModelCompanionResolver? resolver = null, string? platform = null, string? skeleton = null,
        ClassicModelInstall? classicInstall = null, ModelReadPurpose purpose = ModelReadPurpose.Inspection)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(output);
        var appOptions = CreateAppOptions(game, platform: platform, skeleton: skeleton, classicInstall: classicInstall);
        if (purpose == ModelReadPurpose.Conversion)
        {
            appOptions = WithExportLight(appOptions, Scene.ClassicExportLightMode.Game);
        }

        return new ModelDumpRequest(item, output, _ => BethesdaModelRegistration.CreateCache(), EstimateMemory,
            purpose, includeNative, appOptions, resolver);
    }

    /// <summary>
    ///     The request <c>mesh package</c> uses (AWE's <c>CreatePackageRequest</c>): the same cache, memory estimate, app
    ///     options and companion resolver as conversion, the Blender writer options and the exact zip destination. It
    ///     neither discovers nor launches Blender. The package is what a <c>.blend</c> conversion writes, so the read
    ///     carries the default export light choice (<c>game</c>, <see cref="WithExportLight" />).
    /// </summary>
    /// <param name="item">The planned input; its source stays owned by the caller through execution and retirement.</param>
    /// <param name="output">The zip to publish; resolved to a full path here.</param>
    /// <param name="options">The Shared Blender writer, scale and overwrite options.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="resolver">The companion resolver, or null for Shared's default.</param>
    /// <param name="platform">The console platform of a big-endian input, or null.</param>
    /// <param name="skeleton">The <see cref="BethesdaModelRegistration.SkeletonOption" /> value, or null.</param>
    /// <param name="classicInstall">The classic install the input sits in, or null (<see cref="CreateAppOptions" />).</param>
    /// <param name="sourceSnapshotOutput">Optional borrowed stream for the original document from this exact read.</param>
    /// <returns>The Shared package request.</returns>
    /// <exception cref="ArgumentException">
    ///     The destination is not a <c>.zip</c>, aliases the physical input, the options select another writer, or the
    ///     optional borrowed snapshot stream is not writable or is an identifiable input/output alias.
    /// </exception>
    public static ModelPackageRequest CreatePackageRequest(ModelInputItem item, string output,
        ModelConvertOptions options, string? game, ModelCompanionResolver? resolver = null, string? platform = null,
        string? skeleton = null, ClassicModelInstall? classicInstall = null, Stream? sourceSnapshotOutput = null)
    {
        ArgumentNullException.ThrowIfNull(item);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);
        return new ModelPackageRequest(item, Path.GetFullPath(output), _ => BethesdaModelRegistration.CreateCache(),
            EstimateMemory, options, ModelNativeDetail.Metadata,
            WithExportLight(CreateAppOptions(game, platform: platform, skeleton: skeleton, classicInstall: classicInstall),
                Scene.ClassicExportLightMode.Game),
            resolver, null, sourceSnapshotOutput);
    }

    /// <summary>Inspects one model: a loose file, or one entry of an archive.</summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission, reading and writer planning.</param>
    /// <param name="skeleton">The skeleton file a <c>.kf</c> input binds to (<c>--skeleton</c>), or null to walk up.</param>
    /// <returns>The Shared inspection result, with any unretired handles already retired.</returns>
    /// <exception cref="FileNotFoundException">The skeleton file does not exist.</exception>
    public static Task<ModelInfoResult> InfoAsync(string input, string? entry, string? game, string? platform,
        IReadOnlyList<string>? dataRoots = null, ModelMemoryGate? memory = null,
        CancellationToken cancellationToken = default, string? skeleton = null)
    {
        return InspectAsync(input, entry, dataRoots, memory, skeleton,
            (item, resolver, skeletonPath, install, members) =>
                CreateInspectionRequest(item, game, resolver, platform, skeletonPath, install, members),
            cancellationToken);
    }

    /// <summary>Validates one model's normalized structure without planning any writer (<c>mesh validate</c>).</summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission, reading and validation.</param>
    /// <param name="skeleton">The skeleton file a <c>.kf</c> input binds to (<c>--skeleton</c>), or null to walk up.</param>
    /// <returns>The Shared inspection result with no writer rows; its exit code is 0 or 1 (130 on cancellation).</returns>
    /// <exception cref="FileNotFoundException">The skeleton file does not exist.</exception>
    public static Task<ModelInfoResult> ValidateAsync(string input, string? entry, string? game, string? platform,
        IReadOnlyList<string>? dataRoots = null, ModelMemoryGate? memory = null,
        CancellationToken cancellationToken = default, string? skeleton = null)
    {
        return InspectAsync(input, entry, dataRoots, memory, skeleton,
            (item, resolver, skeletonPath, install, members) =>
                CreateValidationRequest(item, game, resolver, platform, skeletonPath, install, members),
            cancellationToken);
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
    /// <param name="skeleton">The skeleton file a <c>.kf</c> input binds to (<c>--skeleton</c>), or null to walk up.</param>
    /// <param name="layers">The requested layer selection, or null for source defaults.</param>
    /// <returns>The Shared inspection result carrying the one writer's resolved report.</returns>
    /// <exception cref="FileNotFoundException">The skeleton file does not exist.</exception>
    public static Task<ModelInfoResult> FidelityAsync(string input, string? entry, string format, double scale,
        string? game, string? platform, IReadOnlyList<string>? dataRoots = null, ModelMemoryGate? memory = null,
        CancellationToken cancellationToken = default, string? skeleton = null, ModelLayerSelection? layers = null)
    {
        var options = new ModelConvertOptions(format, scale, layers: layers);
        return InspectAsync(input, entry, dataRoots, memory, skeleton,
            (item, resolver, skeletonPath, install, _) =>
                CreateFidelityRequest(item, options, game, resolver, platform, skeletonPath, install),
            cancellationToken);
    }

    /// <summary>
    ///     Streams one model's exact document as Shared JSON (<c>mesh dump</c>, AWE's <c>DumpAsync</c>): opens the input
    ///     and its companion source, runs the Shared <see cref="ModelDumpOperation" /> against the borrowed destination,
    ///     retires the returned handles, and closes the sources.
    /// </summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="output">The borrowed UTF-8 destination, left open on every outcome.</param>
    /// <param name="includeNative">Whether to retain full native payloads and raw bytes instead of metadata only.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission, reading and serialization.</param>
    /// <param name="skeleton">The skeleton file a <c>.kf</c> input binds to (<c>--skeleton</c>), or null to walk up.</param>
    /// <param name="purpose">Inspection by default; Conversion may decode images without preparing a writer.</param>
    /// <returns>The Shared terminal result (exit 0 complete, 1 failed, 2 ambiguous, 130 canceled), handles retired.</returns>
    /// <exception cref="FileNotFoundException">The skeleton file does not exist.</exception>
    /// <remarks>
    ///     Inspection is pixel-free; Conversion may decode images through the same admitted read lifetime. Output is
    ///     incremental: a failed or canceled dump may leave partial JSON. A caller needing an atomic file uses
    ///     <see cref="DumpToFileAsync" />.
    /// </remarks>
    public static async Task<ModelDumpResult> DumpAsync(string input, string? entry, Stream output,
        bool includeNative, string? game, string? platform, IReadOnlyList<string>? dataRoots = null,
        ModelMemoryGate? memory = null, CancellationToken cancellationToken = default, string? skeleton = null,
        ModelReadPurpose purpose = ModelReadPurpose.Inspection)
    {
        ArgumentNullException.ThrowIfNull(output);
        await using var skeletonCompanion = BethesdaSkeletonCompanion.Open(skeleton);
        await using var opened = await OpenSingleAsync(input, entry, cancellationToken).ConfigureAwait(false);
        var install = ClassicModelInstall.Detect(input);
        await using var companions = OpenCompanionsFor(opened.Source, input, dataRoots, install);
        var resolver = ComposeResolver(companions, skeletonCompanion);
        // A member model decodes its rasters while it is placed, which only the Conversion purpose admits.
        var request = CreateDumpRequest(opened.Item, output, includeNative, game, resolver, platform,
            skeletonCompanion?.Path, install,
            opened.Source is OblivionPspMemberSource ? ModelReadPurpose.Conversion : purpose);
        var result = await new ModelDumpOperation(CreateReaders(), memory ?? ModelProcessMemoryObserver.CreateGate())
            .ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        await RetireReturnedResourcesAsync(result).ConfigureAwait(false);
        return result;
    }

    /// <summary>
    ///     Dumps one model to a file (<c>mesh dump --output</c>, AWE's staged source-JSON export): the JSON is generated
    ///     into a sibling temporary file through <see cref="StagedStreamExport.WriteGeneratedAsync(string, Func{Stream, CancellationToken, Task}, bool, Action, CancellationToken)" /> and published only
    ///     when the Shared operation reports a complete envelope, so a failed dump never leaves a partial file.
    /// </summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="outputPath">The JSON file to publish.</param>
    /// <param name="overwrite">Whether an existing file may be replaced.</param>
    /// <param name="includeNative">Whether to retain full native payloads and raw bytes instead of metadata only.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission, reading, serialization and publication.</param>
    /// <param name="skeleton">The skeleton file a <c>.kf</c> input binds to (<c>--skeleton</c>), or null to walk up.</param>
    /// <param name="purpose">Inspection by default; Conversion may decode images without preparing a writer.</param>
    /// <returns>The completed Shared result (exit 0), handles retired.</returns>
    /// <exception cref="IOException">
    ///     The destination is the model input, a directory, or an existing file without <paramref name="overwrite" />
    ///     (checked before reading); or publication failed.
    /// </exception>
    /// <exception cref="InvalidDataException">The operation did not complete the envelope; nothing was published.</exception>
    /// <exception cref="OperationCanceledException">The dump was canceled; nothing was published.</exception>
    public static async Task<ModelDumpResult> DumpToFileAsync(string input, string? entry, string outputPath,
        bool overwrite, bool includeNative, string? game, string? platform, IReadOnlyList<string>? dataRoots = null,
        ModelMemoryGate? memory = null, CancellationToken cancellationToken = default, string? skeleton = null,
        ModelReadPurpose purpose = ModelReadPurpose.Inspection)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        var destination = ModelPathPolicy.NormalizeAbsolute(outputPath);
        if (ModelPathPolicy.Comparer.Equals(destination, ModelPathPolicy.NormalizeAbsolute(input)))
        {
            throw new IOException($"The dump destination '{destination}' is the model input itself.");
        }

        if (Directory.Exists(destination))
        {
            throw new IOException($"The dump destination '{destination}' is a directory.");
        }

        if (!overwrite && File.Exists(destination))
        {
            throw new IOException($"The dump file '{destination}' already exists; pass --overwrite to replace it.");
        }

        ModelDumpResult? completed = null;
        await StagedStreamExport.WriteGeneratedAsync(destination, async (output, token) =>
        {
            var result = await DumpAsync(input, entry, output, includeNative, game, platform, dataRoots, memory, token,
                    skeleton, purpose)
                .ConfigureAwait(false);
            if (result.Status == ModelInfoStatus.Canceled)
            {
                throw new OperationCanceledException(result.Reason ?? "The model dump was canceled.", token);
            }

            if (!result.OutputComplete || result.ExitCode != 0)
            {
                throw new InvalidDataException($"The model dump did not complete ({result.Status}): " +
                                               (result.Reason ?? result.CleanupFailure ?? "the JSON output is incomplete."));
            }

            completed = result;
        }, overwrite, cancellationToken: cancellationToken).ConfigureAwait(false);
        return completed ?? throw new InvalidDataException("The model dump returned no result.");
    }

    /// <summary>
    ///     Writes the Blender package (<c>package.zip</c>: manifest, streams, images) for one model without running
    ///     Blender (<c>mesh package</c>, AWE's <c>PackageAsync</c>): opens the input and its companion source, runs the
    ///     Shared <see cref="ModelPackageOperation" />, retires the returned handles, and closes the sources.
    /// </summary>
    /// <param name="input">The model file or archive.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="output">The zip to publish (a <c>.zip</c> name; resolved to a full path).</param>
    /// <param name="scale">The finite positive multiplier applied after conversion to meters.</param>
    /// <param name="overwrite">Whether an existing zip may be replaced; otherwise the item is Skipped (exit 0).</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels probing, admission, reading, planning and packaging.</param>
    /// <param name="skeleton">The skeleton file a <c>.kf</c> input binds to (<c>--skeleton</c>), or null to walk up.</param>
    /// <param name="sourceSnapshotPath">Optional exact same-read Conversion/Metadata JSON sidecar; null preserves package-only behavior.</param>
    /// <returns>The Shared result, handles retired; with a sidecar, only a complete Converted/exit-zero pair returns.</returns>
    /// <exception cref="ArgumentException">The output is not a <c>.zip</c> name or aliases the physical input.</exception>
    /// <exception cref="IOException">
    ///     A requested sidecar collides with a known input/output, is an existing file without overwrite, or the pair
    ///     failed staging, packaging, retirement or publication. A ZIP already published is retained.
    /// </exception>
    /// <exception cref="OperationCanceledException">
    ///     A requested sidecar was canceled before its final publication. A ZIP already published is retained.
    /// </exception>
    /// <remarks>
    ///     The operation's preflight is <see cref="ModelBlendWriter.PreflightPackage" />: it parses the writer options and
    ///     locates no tool, so a missing, unknown or rejected host Blender cannot fail packaging. The package is staged
    ///     beside the output and moved into place, so a failed write never leaves a partial output; a destination that
    ///     appears during the run is reported as Skipped, never replaced without <paramref name="overwrite" />.
    ///     An optional sidecar is staged separately and published after the successful ZIP and sink flush/close.
    ///     A sidecar failure throws while retaining any published ZIP and the prior public sidecar. Filesystem links
    ///     and unspecified companion aliases remain caller responsibilities under the ordinary lexical path policy.
    /// </remarks>
    public static async Task<ModelPackageResult> PackageAsync(string input, string? entry, string output,
        double scale, bool overwrite, string? game, string? platform, IReadOnlyList<string>? dataRoots = null,
        ModelMemoryGate? memory = null, CancellationToken cancellationToken = default, string? skeleton = null,
        string? sourceSnapshotPath = null)
    {
        if (sourceSnapshotPath is null)
        {
            return await PackageCoreAsync(input, entry, output, scale, overwrite, game, platform, dataRoots, memory,
                cancellationToken, skeleton, null).ConfigureAwait(false);
        }

        var destination = ValidatePackageSnapshotPaths(input, output, sourceSnapshotPath, overwrite, skeleton);
        ModelPackageResult? completed = null;
        try
        {
            await StagedStreamExport.WriteGeneratedAsync(destination, async (snapshot, token) =>
            {
                completed = await PackageCoreAsync(input, entry, output, scale, overwrite, game, platform, dataRoots,
                    memory, token, skeleton, snapshot).ConfigureAwait(false);
                if (completed.Outcome == ModelItemOutcome.Canceled)
                {
                    throw new OperationCanceledException("Source snapshot pair incomplete: packaging canceled.", token);
                }

                if (completed.Outcome != ModelItemOutcome.Converted || completed.ExitCode != 0)
                {
                    // Preserve the ordinary explicit source/writer refusal and memory diagnostic for producer classification.
                    throw new InvalidDataException($"{completed.Outcome}: {completed.Reason ?? completed.CleanupFailure}" +
                        Environment.NewLine + "Source snapshot pair incomplete: no sidecar was published.");
                }
            }, overwrite, cancellationToken: cancellationToken).ConfigureAwait(false);
        }
        catch (Exception failure) when (completed?.Outcome == ModelItemOutcome.Converted &&
                                        failure is not (OutOfMemoryException or StackOverflowException or AccessViolationException))
        {
            var message = $"Source snapshot pair incomplete after package publication: '{output}' remains; " +
                          $"sidecar '{destination}' was not published. {failure.Message}";
            if (failure is OperationCanceledException && cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(message, failure, cancellationToken);
            }

            throw new IOException(message, failure);
        }
        catch (Exception failure) when (completed is null &&
                                        failure is not (OutOfMemoryException or StackOverflowException or AccessViolationException))
        {
            var message = "Source snapshot pair incomplete: staging, packaging or source retirement failed before " +
                          "the pair completed. Any ZIP already published was retained. " + failure.Message;
            if (failure is OperationCanceledException && cancellationToken.IsCancellationRequested)
            {
                throw new OperationCanceledException(message, failure, cancellationToken);
            }

            throw new IOException(message, failure);
        }
        catch (AggregateException failure)
        {
            throw new IOException("Source snapshot pair incomplete: generated output and owned-stage cleanup failed. " +
                                  "Any published package was retained. " + failure.Message, failure);
        }

        return completed ?? throw new InvalidDataException("Source snapshot pair incomplete: no package result.");
    }

    /// <summary>Checks all known public destination identities before creating a stage or opening model sources.</summary>
    private static string ValidatePackageSnapshotPaths(string input, string output, string snapshot, bool overwrite,
        string? skeleton)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentException.ThrowIfNullOrWhiteSpace(output);
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshot);
        var physicalInput = ModelPathPolicy.NormalizeAbsolute(input);
        var package = ModelPathPolicy.NormalizeAbsolute(output);
        var destination = ModelPathPolicy.NormalizeAbsolute(snapshot);
        if (!string.Equals(Path.GetExtension(package), ".zip", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("A model package requires a .zip destination.", nameof(output));
        }

        if (ModelPathPolicy.Comparer.Equals(package, physicalInput) ||
            ModelPathPolicy.Comparer.Equals(destination, physicalInput) ||
            ModelPathPolicy.Comparer.Equals(destination, package))
        {
            throw new IOException("The source snapshot, package and physical input must have distinct paths.");
        }

        if (skeleton is not null &&
            (ModelPathPolicy.Comparer.Equals(destination, ModelPathPolicy.NormalizeAbsolute(skeleton)) ||
             ModelPathPolicy.Comparer.Equals(package, ModelPathPolicy.NormalizeAbsolute(skeleton))))
        {
            throw new IOException("The package or source snapshot destination aliases the explicitly named skeleton companion.");
        }

        if (Directory.Exists(package) || Directory.Exists(destination))
        {
            throw new IOException("The package and source snapshot destinations must be files, not existing directories.");
        }

        if (!overwrite && File.Exists(destination))
        {
            throw new IOException($"The source snapshot '{destination}' already exists; pass --overwrite to replace it.");
        }

        return destination;
    }

    /// <summary>Runs exactly one shared package read, retaining the original source/companion retirement lifetime.</summary>
    private static async Task<ModelPackageResult> PackageCoreAsync(string input, string? entry, string output,
        double scale, bool overwrite, string? game, string? platform, IReadOnlyList<string>? dataRoots,
        ModelMemoryGate? memory, CancellationToken cancellationToken, string? skeleton, Stream? sourceSnapshotOutput)
    {
        await using var skeletonCompanion = BethesdaSkeletonCompanion.Open(skeleton);
        await using var opened = await OpenSingleAsync(input, entry, cancellationToken).ConfigureAwait(false);
        var install = ClassicModelInstall.Detect(input);
        await using var companions = OpenCompanionsFor(opened.Source, input, dataRoots, install);
        var resolver = ComposeResolver(companions, skeletonCompanion);
        var request = CreatePackageRequest(opened.Item, output, new ModelConvertOptions(BlendFormat, scale, overwrite),
            game, resolver, platform, skeletonCompanion?.Path, install, sourceSnapshotOutput);
        var result = await new ModelPackageOperation(CreateReaders(), memory ?? ModelProcessMemoryObserver.CreateGate())
            .ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        await RetireReturnedResourcesAsync(result).ConfigureAwait(false);
        return result;
    }

    /// <summary>Converts a model file, a directory of models, or archive entries through the Shared operation.</summary>
    /// <param name="input">
    ///     A model file, a directory, an archive (<see cref="IsArchive" />) or an Oblivion PSP pack
    ///     (<see cref="TryOpenMembers" />: a <c>GR.ARC</c>, a UMD image, or a build folder when an entry is given).
    /// </param>
    /// <param name="entry">For an archive or a pack, one entry path; null converts every recognized entry.</param>
    /// <param name="output">A destination directory, or an exact file name for a single input.</param>
    /// <param name="options">The Shared writer, scale and overwrite options.</param>
    /// <param name="game">The game whose units apply, or null.</param>
    /// <param name="platform">The console platform of a big-endian input (<c>x360</c> or <c>ps3</c>), or null.</param>
    /// <param name="dataRoots">Data folders to resolve textures from, earlier first; null or empty infers one.</param>
    /// <param name="memory">The memory admission gate; null uses the process observer's gate.</param>
    /// <param name="cancellationToken">Cancels planning, reading, writing and external execution.</param>
    /// <param name="skeleton">
    ///     The skeleton file every <c>.kf</c> input binds to (<c>--skeleton</c>), or null for each to walk up to its own
    ///     nearest ancestor <c>skeleton.nif</c>.
    /// </param>
    /// <param name="toolSettings">
    ///     The shared external-tool settings the Blender writer locates Blender through (after an explicit
    ///     <c>blender</c> option in <paramref name="options" />), or null for the default per-user store.
    /// </param>
    /// <param name="gameLight">
    ///     The export light choice (<c>--light</c>): the model registry's only lit format is the Shadowkey zone, which on
    ///     true (<c>game</c>, the default) reads exactly as without the option (its static light rows, no light row
    ///     added) and on false (<c>none</c>) writes the plain unlit colors with the "unlit export requested" row
    ///     (<see cref="WithUnlitExportRow" />). Every other format, a Battlespire <c>.3D</c> or a Redguard <c>.3DC</c>
    ///     included, reads as before either way; the Arena, Battlespire and Redguard scenes are lit by
    ///     <c>BethesdaSceneWorkflow.ConvertAsync</c>.
    /// </param>
    /// <returns>The Shared per-item results; returned handles are retired before the sources close.</returns>
    /// <exception cref="FileNotFoundException">The skeleton file does not exist.</exception>
    public static async Task<ModelConvertResult> ConvertAsync(string input, string? entry, string output,
        ModelConvertOptions options, string? game, string? platform, IReadOnlyList<string>? dataRoots = null,
        ModelMemoryGate? memory = null, CancellationToken cancellationToken = default, string? skeleton = null,
        ExternalToolSettings? toolSettings = null, bool gameLight = true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        ArgumentNullException.ThrowIfNull(options);
        await using var skeletonCompanion = BethesdaSkeletonCompanion.Open(skeleton);
        var full = Path.GetFullPath(input);
        IAssetSource source;
        IAsyncEnumerable<ModelInputItem> inputs;
        // The call's one pack probe (TryOpenMembers); its result is passed on, never asked again.
        var members = TryOpenMembers(full, entry);
        if (members is not null)
        {
            source = members;
            inputs = MemberInputs(members, full, entry, cancellationToken);
        }
        else if (Directory.Exists(full))
        {
            if (entry is not null)
            {
                throw new ArgumentException(EntryNeedsArchive, nameof(entry));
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
            var opened = await OpenSingleCoreAsync(full, entry, cancellationToken).ConfigureAwait(false);
            source = opened.Source;
            inputs = Single(opened.Item);
        }

        await using (source.ConfigureAwait(false))
        {
            var install = ClassicModelInstall.Detect(full);
            await using var companions = OpenCompanionsFor(source, full, dataRoots, install);
            var resolver = ComposeResolver(companions, skeletonCompanion);
            var request = new ModelConvertRequest(
                await ModelInputExpansion.CreateRequestAsync(inputs, output, options, cancellationToken: cancellationToken)
                    .ConfigureAwait(false),
                _ => BethesdaModelRegistration.CreateCache(), EstimateMemory,
                appOptions: WithExportLight(
                    CreateAppOptions(game, platform: platform, skeleton: skeletonCompanion?.Path, classicInstall: install),
                    gameLight ? Scene.ClassicExportLightMode.Game : Scene.ClassicExportLightMode.None),
                companionResolver: resolver);
            var writers = CreateWriters(toolSettings);
            var result = await new ModelConvertOperation(
                    new ModelOutputPlanner(WithUnlitExportRow(CreateReaders()), writers), writers,
                    memory ?? ModelProcessMemoryObserver.CreateGate())
                .ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
            await RetireReturnedResourcesAsync(result).ConfigureAwait(false);
            return result;
        }
    }

    /// <summary>Retires the input stream and cache a dump returned unretired (AWE's rule: retry before the source closes).</summary>
    /// <param name="result">The dump result; its cleanup failure stays reported after a successful retry.</param>
    /// <returns>Completion after the returned input and cache got another retirement attempt.</returns>
    public static ValueTask RetireReturnedResourcesAsync(ModelDumpResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return RetireAsync(result.UnretiredInput, result.UnretiredCache);
    }

    /// <summary>Retires the input stream and cache a package run returned unretired (AWE's rule).</summary>
    /// <param name="result">The package result; its cleanup failure stays reported after a successful retry.</param>
    /// <returns>Completion after the returned input and cache got another retirement attempt.</returns>
    public static ValueTask RetireReturnedResourcesAsync(ModelPackageResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        return RetireAsync(result.UnretiredInput, result.UnretiredCache);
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
    ///     Opens the companion source for an input (see the type remarks): the classic source for an input the classic
    ///     XnGine readers take, else the Bethesda texture source over the explicit data roots or the inferred one (an
    ///     archive's own folder, or the nearest ancestor of a loose input holding a <c>textures</c> folder), else none.
    ///     The classic install is detected here (<see cref="ClassicModelInstall.Detect" />).
    /// </summary>
    /// <param name="input">The model file, directory or archive.</param>
    /// <param name="dataRoots">Explicit data roots, or null or empty to infer.</param>
    /// <returns>The companion source the caller owns and disposes, or null when no data root applies.</returns>
    /// <exception cref="DirectoryNotFoundException">An explicit data root does not exist.</exception>
    public static IModelCompanionSource? OpenTextureCompanions(string input, IReadOnlyList<string>? dataRoots)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        return OpenTextureCompanions(input, dataRoots, ClassicModelInstall.Detect(input));
    }

    /// <summary>
    ///     Opens the companion source for an input with the install the caller already detected for it, so the app
    ///     options and the companion data root come from one detection (cut-1c plan section 7).
    /// </summary>
    /// <param name="input">The model file, directory or archive.</param>
    /// <param name="dataRoots">Explicit data roots, or null or empty to infer.</param>
    /// <param name="install">The classic install the input sits in, or null.</param>
    /// <returns>
    ///     <see cref="ClassicModelCompanions" /> for a classic input (<see cref="IsClassicInput" />) over the explicit data
    ///     roots, else the install root followed by the input's own folder (a directory input is its own folder); for
    ///     any other input <see cref="BethesdaTextureCompanions" /> over the explicit or inferred Data root, or null
    ///     when none applies (Shared's default resolver).
    /// </returns>
    /// <exception cref="DirectoryNotFoundException">An explicit data root does not exist.</exception>
    internal static IModelCompanionSource? OpenTextureCompanions(string input, IReadOnlyList<string>? dataRoots,
        ClassicModelInstall? install)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        var full = Path.GetFullPath(input);
        if (IsClassicInput(full, install))
        {
            return ClassicModelCompanions.OpenDataRoots(ChooseClassicDataRoots(full, dataRoots, install));
        }

        if (IsSiblingCompanionInput(full))
        {
            // A Shadowkey zone's companions are always its siblings, which Shared's default within-source resolver
            // finds. A Bethesda texture source would answer for them instead and find nothing: the Data-root inference
            // walks up to the first ancestor holding a textures folder (Sample/ itself, for every staged build).
            return null;
        }

        if (dataRoots is { Count: > 0 })
        {
            return BethesdaTextureCompanions.OpenDataRoots(dataRoots);
        }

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

    /// <summary>
    ///     Whether an input's companions are always the files beside it in its own source, so no texture companion
    ///     source may stand in for Shared's default within-source resolver: a Shadowkey zone (<c>.zmp</c>), whose
    ///     <c>.zcp .zsk .ztx .zlu .zfg .ent .sur .zon .pth .stn .pal</c> (and <c>.sta</c>) siblings are its companions.
    ///     The extension is the rule because the zone reader itself names its companions by the zone's stem.
    /// </summary>
    /// <param name="fullPath">The input's full path.</param>
    /// <returns>True for an input whose companions are its siblings.</returns>
    internal static bool IsSiblingCompanionInput(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        return string.Equals(Path.GetExtension(fullPath), ".zmp", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     Whether the classic XnGine readers take an input, so its companions are the classic ones (cut-1c plan section
    ///     7): it sits in a Daggerfall, Battlespire or Redguard install, it is an XnGine BSA or a Redguard ROB by content
    ///     (<see cref="IsXnGineArchive" />), or it is a loose file whose name is a classic model name
    ///     (<see cref="IsClassicModelName" />). A NIF (or any other) input outside such an install keeps the Bethesda
    ///     companions, so its texture lookups and Shared's basename fallback are unchanged.
    /// </summary>
    /// <param name="fullPath">The input's full path.</param>
    /// <param name="install">The classic install the input sits in, or null.</param>
    /// <returns>True for a classic input.</returns>
    internal static bool IsClassicInput(string fullPath, ClassicModelInstall? install)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        if (install is { IsXnGineGame: true })
        {
            return true;
        }

        if (!File.Exists(fullPath))
        {
            return false;
        }

        return IsXnGineArchive(fullPath) || (!IsArchive(fullPath) && IsClassicModelName(Path.GetFileName(fullPath)));
    }

    /// <summary>
    ///     Whether a path names an archive the workflow opens (the archive itself is opened by content): a Bethesda
    ///     <c>.bsa</c> or <c>.ba2</c> by extension, or (cut-1c slice 8) a <c>.bs6</c> that is an XnGine BSA
    ///     (<see cref="XnGineBsaParser.TryProbe" />, Battlespire's 3D.BS6) or a <c>.rob</c> that is a Redguard ROB
    ///     (<see cref="RedguardRobParser.TryProbe" />), and since slice S8 of the BoS level plan a <c>.clp</c> that is a
    ///     Brotherhood of Steel clump (<see cref="BosClumpBackend.TryProbe" />: the magic and the table CRC). A <c>.bs6</c>,
    ///     <c>.rob</c> or <c>.clp</c> that fails its probe (a Battlespire level such as DMKA.BS6, whose header word is
    ///     <c>GNRL</c>; the Xbox disc's empty movies.clp) or does not exist is not an archive, so it takes the single-file
    ///     path.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <returns>True for an archive input.</returns>
    public static bool IsArchive(string path)
    {
        var extension = Path.GetExtension(path);
        if (string.Equals(extension, ".bsa", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(extension, ".ba2", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (string.Equals(extension, ".bs6", StringComparison.OrdinalIgnoreCase))
        {
            return File.Exists(path) && XnGineBsaParser.TryProbe(path);
        }

        if (string.Equals(extension, ".clp", StringComparison.OrdinalIgnoreCase))
        {
            return File.Exists(path) && BosClumpBackend.TryProbe(path);
        }

        return string.Equals(extension, ".rob", StringComparison.OrdinalIgnoreCase) && File.Exists(path) &&
               RedguardRobParser.TryProbe(path);
    }

    /// <summary>
    ///     Whether a file is a classic XnGine container by content, whatever its extension: an XnGine BSA, numbered or
    ///     named (ARCH3D.BSA, 3D.BSA, 3D.BS6), or a Redguard ROB, the probes the archive layer opens them with.
    /// </summary>
    /// <param name="path">A file path.</param>
    /// <returns>True when either probe accepts the file.</returns>
    internal static bool IsXnGineArchive(string path)
    {
        return File.Exists(path) && (XnGineBsaParser.TryProbe(path) || RedguardRobParser.TryProbe(path));
    }

    /// <summary>
    ///     Whether a path's last segment is a name the classic XnGine readers' inputs carry: a <c>.3D</c> or <c>.3DC</c>
    ///     file or entry (Redguard and Battlespire loose meshes, Battlespire archive entries, and the <c>NAME.3D</c> a ROB
    ///     segment is listed as), or a numbered XnGine record (a canonical decimal id with the <c>~k</c> suffix of a later
    ///     duplicate, <see cref="XnGineBsaBackend.TryParseNumberedName" />: ARCH3D's entries, and its records extracted
    ///     loose). No Gamebryo NIF, Starfield or Shadowkey input carries such a name.
    /// </summary>
    /// <param name="path">A file path or an entry's virtual path.</param>
    /// <returns>True for a classic model name.</returns>
    internal static bool IsClassicModelName(string path)
    {
        ArgumentNullException.ThrowIfNull(path);
        var name = path[(path.LastIndexOfAny(['/', '\\']) + 1)..];
        var extension = Path.GetExtension(name);
        return string.Equals(extension, ".3d", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(extension, ".3dc", StringComparison.OrdinalIgnoreCase) ||
               XnGineBsaBackend.TryParseNumberedName(name, out _, out _);
    }

    /// <summary>
    ///     Runs one Shared inspection of a single explicitly named model: opens it, detects its classic install and opens
    ///     its companion source, builds the request, executes it and retires the returned handles before the sources close.
    ///     The request factory's last argument says whether the model is an Oblivion PSP member's
    ///     (<see cref="OblivionPspMemberSource" />): its reader decodes rasters while it places the model, so inspection and
    ///     validation resolve fidelity for it (the form <c>scene info</c> uses for zones), and it takes no companion source.
    /// </summary>
    private static async Task<ModelInfoResult> InspectAsync(string input, string? entry,
        IReadOnlyList<string>? dataRoots, ModelMemoryGate? memory, string? skeleton,
        Func<ModelInputItem, ModelCompanionResolver?, string?, ClassicModelInstall?, bool, ModelInfoRequest>
            createRequest,
        CancellationToken cancellationToken)
    {
        await using var skeletonCompanion = BethesdaSkeletonCompanion.Open(skeleton);
        await using var opened = await OpenSingleAsync(input, entry, cancellationToken).ConfigureAwait(false);
        var install = ClassicModelInstall.Detect(input);
        await using var companions = OpenCompanionsFor(opened.Source, input, dataRoots, install);
        var resolver = ComposeResolver(companions, skeletonCompanion);
        var request = createRequest(opened.Item, resolver, skeletonCompanion?.Path, install,
            opened.Source is OblivionPspMemberSource);
        var result = await new ModelInfoOperation(CreateReaders(), CreateWriters(), memory ?? ModelProcessMemoryObserver.CreateGate())
            .ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
        await RetireAsync(result.UnretiredInput, result.UnretiredCache).ConfigureAwait(false);
        return result;
    }

    /// <summary>
    ///     The companion resolver a request carries: the companion source's (or none, for Shared's default), with the
    ///     <c>--skeleton</c> companion composed over it when one was given.
    /// </summary>
    private static ModelCompanionResolver? ComposeResolver(IModelCompanionSource? companions,
        BethesdaSkeletonCompanion? skeleton)
    {
        var inner = companions is null ? null : new ModelCompanionResolver(companions.ResolveAsync);
        return skeleton is null ? inner : skeleton.Compose(inner);
    }

    /// <summary>
    ///     Opens one explicitly named model: a loose file in its folder, one archive entry, or one member model of an
    ///     Oblivion PSP pack (a <c>GR.ARC</c>, a UMD image, or a build folder when an entry is named;
    ///     <see cref="TryOpenMembers" />, the call's one pack probe), which needs an entry naming
    ///     <c>&lt;member&gt;/&lt;NNNN&gt;.clump</c> or <c>.rws</c>.
    /// </summary>
    /// <param name="input">The model file, archive or pack.</param>
    /// <param name="entry">The entry path; required for archives and packs, rejected for loose files.</param>
    /// <param name="cancellationToken">Cancels the archive or pack enumeration.</param>
    /// <returns>The opened source and its one item; disposing it releases the source.</returns>
    /// <exception cref="FileNotFoundException">The input does not exist, or the archive or pack has no such entry.</exception>
    /// <exception cref="ArgumentException">An entry was given for a loose file, or none for an archive or a pack.</exception>
    internal static async Task<OpenedModel> OpenSingleAsync(string input, string? entry,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(input);
        var full = Path.GetFullPath(input);
        if (TryOpenMembers(full, entry) is { } members)
        {
            return await OpenMemberAsync(members, full, entry, cancellationToken).ConfigureAwait(false);
        }

        return await OpenSingleCoreAsync(full, entry, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Opens one explicitly named model that is no pack member: a loose file in its folder, or one archive entry.</summary>
    /// <param name="full">The model file or archive, a full path whose pack probe is done.</param>
    /// <param name="entry">The archive entry path; required for archives, rejected for loose files.</param>
    /// <param name="cancellationToken">Cancels the archive enumeration.</param>
    /// <returns>The opened source and its one item; disposing it releases the source.</returns>
    /// <exception cref="FileNotFoundException">The input does not exist, or the archive has no such entry.</exception>
    /// <exception cref="ArgumentException">An entry was given for a loose file, or none for an archive.</exception>
    private static async Task<OpenedModel> OpenSingleCoreAsync(string full, string? entry,
        CancellationToken cancellationToken)
    {
        if (!File.Exists(full))
        {
            throw new FileNotFoundException("The model input must be an existing file.", full);
        }

        if (!IsArchive(full))
        {
            if (entry is not null)
            {
                throw new ArgumentException(EntryNeedsArchive, nameof(entry));
            }

            var folder = OpenLooseFolder(full);
            return new OpenedModel(folder, LooseFileItem(folder, full));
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
    /// <param name="archivePath">The archive's full path.</param>
    /// <returns>The source the caller owns and disposes.</returns>
    internal static BethesdaBrowseSource OpenArchive(string archivePath)
    {
        var session = AssetBrowseSession.TryOpenGameArchive(archivePath) ?? AssetBrowseSession.OpenArchive(archivePath);
        return new BethesdaBrowseSource(session);
    }

    /// <summary>
    ///     The one probe of a workflow call for an Oblivion PSP pack: a file by its content (a <c>GR.ARC</c> by the pack's
    ///     exact arithmetic; a disc image by mounting it once to look for <c>PSP_GAME/USRDIR/GR.ARC</c>), a directory only
    ///     when an entry is named (a build folder holding the pack). Its result is passed on and never asked again in the
    ///     same call; any other input is not probed and keeps its route. A path the probe cannot list or read, and an image
    ///     or file whose probe or mount throws, answers null, so it keeps the route and the refusal it had.
    /// </summary>
    /// <param name="fullPath">The input's full path.</param>
    /// <param name="entry">The <c>--entry</c> value, or null.</param>
    /// <returns>The member source the caller owns and disposes, or null.</returns>
    /// <remarks>
    ///     The exceptions answered with null are the ones the probe's path throws: <see cref="IOException" /> and
    ///     <see cref="UnauthorizedAccessException" /> (a folder listed or a file opened, a read past the end),
    ///     <see cref="InvalidDataException" /> and <see cref="NotSupportedException" /> (an image or a pack that does not
    ///     parse, a CHD codec not read), and, for a disc image input (<c>.iso</c>, <c>.xiso</c>, <c>.chd</c>) only,
    ///     <see cref="ArgumentException" /> and <see cref="InvalidOperationException" /> (the guards of the CHD, disc
    ///     image and stream readers, reached with values taken from a damaged image); on a <c>GR.ARC</c> or a build folder
    ///     those two pass, so a defect of the pack reader is not hidden.
    /// </remarks>
    internal static OblivionPspMemberSource? TryOpenMembers(string fullPath, string? entry)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        if (!File.Exists(fullPath) && (entry is null || !Directory.Exists(fullPath)))
        {
            return null;
        }

        try
        {
            return OblivionPspMemberSource.TryOpen(fullPath);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
                                          NotSupportedException ||
                                      (error is ArgumentException or InvalidOperationException &&
                                       HasDiscImageExtension(fullPath)))
        {
            // No pack can be read here: the input keeps the route and the refusal it had.
            return null;
        }
    }

    /// <summary>Whether a path carries a disc image extension (<c>.iso</c>, <c>.xiso</c>, <c>.chd</c>), any case.</summary>
    private static bool HasDiscImageExtension(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".iso", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".xiso", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".chd", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    ///     The inputs of a pack: every member model, or with an entry only the model it names, enumerated with its member as
    ///     the prefix so that only that member is read.
    /// </summary>
    /// <param name="members">The opened pack.</param>
    /// <param name="fullPath">The input's full path, the container the outputs are named after.</param>
    /// <param name="entry">The <c>--entry</c> value, or null.</param>
    /// <param name="cancellationToken">Cancels the enumeration.</param>
    /// <returns>The borrowed items, enumerated lazily.</returns>
    internal static async IAsyncEnumerable<ModelInputItem> MemberInputs(OblivionPspMemberSource members,
        string fullPath, string? entry, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(members);
        string? wanted = null;
        string? prefix = null;
        if (entry is not null)
        {
            wanted = AssetPath.Normalize(entry.Replace('\\', '/'));
            var slash = wanted.LastIndexOf('/');
            prefix = slash < 0 ? wanted : wanted[..slash];
        }

        var selected = ModelInputExpansion.ContainerAsync(members, fullPath,
            wanted is null ? null : candidate => members.PathComparer.Equals(candidate.Reference.Path, wanted),
            prefix, wanted is not null, cancellationToken);
        await foreach (var item in selected.ConfigureAwait(false))
        {
            yield return item;
        }
    }

    /// <summary>
    ///     Opens the one member model an entry names (<see cref="OpenSingleAsync" />), enumerating its member alone; the pack
    ///     is disposed when this fails.
    /// </summary>
    private static async Task<OpenedModel> OpenMemberAsync(OblivionPspMemberSource members, string fullPath,
        string? entry, CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(entry))
            {
                throw new ArgumentException(MemberNeedsEntry, nameof(entry));
            }

            var wanted = AssetPath.Normalize(entry.Replace('\\', '/'));
            var slash = wanted.LastIndexOf('/');
            var member = slash < 0 ? wanted : wanted[..slash];
            var listed = 0;
            string? first = null;
            string? last = null;
            await foreach (var candidate in members.EnumerateAsync(member, cancellationToken).ConfigureAwait(false))
            {
                if (members.PathComparer.Equals(candidate.Reference.Path, wanted))
                {
                    var item = ModelInputItem.ContainerEntry(new ModelSourceItem(members, candidate), fullPath,
                        candidate.Reference.Path, explicitlyNamed: true);
                    return new OpenedModel(members, item);
                }

                listed++;
                first ??= candidate.Reference.Path;
                last = candidate.Reference.Path;
            }

            // What the member does list, so that a wrong address can be corrected from the message.
            string holds;
            if (listed == 0)
            {
                holds = $"the pack lists no model under '{member}'";
            }
            else if (listed == 1)
            {
                holds = $"the member lists one model, {first}";
            }
            else
            {
                holds = string.Create(CultureInfo.InvariantCulture,
                    $"the member lists {listed} models, the first {first} and the last {last}");
            }

            throw new FileNotFoundException(
                $"The Oblivion PSP pack has no member model '{entry}' ({holds}; name <member>/<NNNN>.clump or .rws; " +
                "scene info reads a whole zone).", fullPath);
        }
        catch
        {
            await members.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>
    ///     The companion source of an opened input: none for an Oblivion PSP member model, whose textures bind through its
    ///     pack (a Bethesda texture source would answer for it instead: the Data-root walk-up finds the first ancestor
    ///     holding a <c>textures</c> folder, <c>Sample/</c> for every staged build), else
    ///     <see cref="OpenTextureCompanions(string, IReadOnlyList{string}, ClassicModelInstall)" />'s.
    /// </summary>
    /// <param name="source">The opened input's source.</param>
    /// <param name="input">The model file, directory, archive or pack.</param>
    /// <param name="dataRoots">Explicit data roots, or null or empty to infer.</param>
    /// <param name="install">The classic install the input sits in, or null.</param>
    /// <returns>The companion source the caller owns and disposes, or null.</returns>
    internal static IModelCompanionSource? OpenCompanionsFor(IAssetSource source, string input,
        IReadOnlyList<string>? dataRoots, ClassicModelInstall? install)
    {
        ArgumentNullException.ThrowIfNull(source);
        return source is OblivionPspMemberSource ? null : OpenTextureCompanions(input, dataRoots, install);
    }

    /// <summary>Opens the folder of a loose model file as its source.</summary>
    /// <param name="fullPath">The loose file's full path.</param>
    /// <returns>The folder source the caller owns and disposes.</returns>
    /// <exception cref="FileNotFoundException">The path has no folder.</exception>
    internal static FolderAssetSource OpenLooseFolder(string fullPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        return new FolderAssetSource(Path.GetDirectoryName(fullPath) ??
                                     throw new FileNotFoundException("The model input has no folder.", fullPath));
    }

    /// <summary>The explicitly named item of a loose model file inside its folder source (<see cref="OpenLooseFolder" />).</summary>
    /// <param name="folder">The file's folder source.</param>
    /// <param name="fullPath">The loose file's full path.</param>
    /// <returns>The planned item; the source stays owned by the caller.</returns>
    internal static ModelInputItem LooseFileItem(IAssetSource folder, string fullPath)
    {
        ArgumentNullException.ThrowIfNull(folder);
        ArgumentException.ThrowIfNullOrWhiteSpace(fullPath);
        var reference = new AssetReference(folder.Id, Path.GetFileName(fullPath));
        return ModelInputItem.File(new ModelSourceItem(folder,
            new AssetEntry(reference, new FileInfo(fullPath).Length, Provenance: fullPath)), fullPath);
    }

    /// <summary>
    ///     The classic companions' data roots (cut-1c plan sections 5 and 7): the explicit list when one is given, else
    ///     the detected install root followed by the input's own folder (a directory input is its own folder), both through
    ///     <see cref="ClassicModelCompanions.ChooseDataRoots" />. For a file this is exactly the list
    ///     <see cref="ClassicModelCompanions.ChooseDataRoots" /> infers on its own, from the same detection; the explicit
    ///     form also covers a directory that is itself the install root, which the walk-up from a path's parent misses.
    /// </summary>
    private static IReadOnlyList<string> ChooseClassicDataRoots(string fullPath, IReadOnlyList<string>? dataRoots,
        ClassicModelInstall? install)
    {
        if (dataRoots is { Count: > 0 })
        {
            return ClassicModelCompanions.ChooseDataRoots(fullPath, dataRoots);
        }

        var inferred = new List<string>(2);
        if (install is not null)
        {
            inferred.Add(install.Root);
        }

        var own = Directory.Exists(fullPath) ? fullPath : Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(own))
        {
            inferred.Add(own);
        }

        return ClassicModelCompanions.ChooseDataRoots(fullPath, inferred);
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
    /// <param name="Source">The opened source the item borrows.</param>
    /// <param name="Item">The one planned item.</param>
    internal sealed record OpenedModel(IAssetSource Source, ModelInputItem Item) : IAsyncDisposable
    {
        /// <summary>Releases the source.</summary>
        public ValueTask DisposeAsync()
        {
            return Source.DisposeAsync();
        }
    }

    /// <summary>
    ///     A classic lit format's reader in a conversion's registry (<see cref="WithUnlitExportRow" />): probing, the format
    ///     id and the inspection capability are the reader's; a read under <c>none</c> puts the "unlit export requested"
    ///     row first on the reader's own document. The choice is checked before the read, so an unknown value is refused
    ///     before the source is read.
    /// </summary>
    private class UnlitExportRowReader : IModelSourceReader
    {
        /// <summary>Wraps a reader.</summary>
        /// <param name="inner">The registered reader.</param>
        internal UnlitExportRowReader(IModelSourceReader inner)
        {
            ArgumentNullException.ThrowIfNull(inner);
            Inner = inner;
        }

        /// <inheritdoc />
        public string FormatId => Inner.FormatId;

        /// <inheritdoc />
        public bool SupportsInspectionWithoutPixelDecoding => Inner.SupportsInspectionWithoutPixelDecoding;

        /// <summary>The registered reader.</summary>
        protected IModelSourceReader Inner { get; }

        /// <inheritdoc />
        public ModelProbeResult Probe(ModelSourceCandidate candidate)
        {
            return Inner.Probe(candidate);
        }

        /// <inheritdoc />
        /// <exception cref="ArgumentException">The export light option holds a value other than game or none.</exception>
        public ModelReadResult Read(ModelSourceItem item, ModelReadContext context, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(context);
            var light = Scene.ClassicExportLight.ModeOf(context.AppOptions);
            var result = Inner.Read(item, context, cancellationToken);
            if (light != Scene.ClassicExportLightMode.None)
            {
                return result;
            }

            var row = Scene.ClassicExportLight.NotAppliedRow(Scene.ClassicExportLight.UnlitExportReason);
            return new ModelReadResult(Scene.ClassicExportLight.WithRow(result.Document, row), result.Coverage);
        }
    }

    /// <summary>
    ///     <see cref="UnlitExportRowReader" /> over a reader that declares its format metadata, which it passes through
    ///     (the catalog and the scene command's <c>dimension:</c> line read it).
    /// </summary>
    private sealed class UnlitExportRowMetadataReader : UnlitExportRowReader, IModelSourceFormatMetadataProvider
    {
        /// <summary>Wraps a reader that declares its format metadata.</summary>
        /// <param name="inner">The registered reader.</param>
        internal UnlitExportRowMetadataReader(IModelSourceReader inner)
            : base(inner)
        {
        }

        /// <inheritdoc />
        public ModelSourceFormatMetadata FormatMetadata => ((IModelSourceFormatMetadataProvider)Inner).FormatMetadata;
    }
}
