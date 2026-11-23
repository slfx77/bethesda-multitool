// SPDX-License-Identifier: 0BSD
using System.Buffers.Binary;
using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Assets;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Formats.Nif.Rendering.Npc.Appearance;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.WorldData.Detail;
#if WINDOWS_GUI
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Formats.SpeedTree;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
#endif

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     Captures a bounded native terrain/material view under explicit neutral lighting, or under the viewer's
///     Fallout 3 / New Vegas / Fallout 4 atmosphere at <c>--hour</c>.
/// </summary>
internal static class WorldTerrainNativeCaptureCommand
{
    /// <summary>The <c>--detail</c> value for Faithful with no row changed, the default (<see cref="DetailMode.Defaults" />).</summary>
    internal const string DetailFaithful = "faithful";

    /// <summary>The <c>--detail</c> value for the Performance preset (<see cref="DetailMode.Performance" />).</summary>
    internal const string DetailPerformance = "performance";

    /// <summary>The <c>--detail</c> value for the Quality preset (<see cref="DetailMode.Quality" />).</summary>
    internal const string DetailQuality = "quality";

    /// <summary>The <c>--detail</c> value that reads the app's saved choices (<see cref="DetailMode.Saved" />).</summary>
    internal const string DetailSaved = "saved";

    /// <summary>The <c>--view</c> value for the fitted orthographic capture, the default (every game).</summary>
    internal const string ViewOrthographic = "orthographic";

    /// <summary>
    ///     The <c>--view</c> value for one perspective frame of Fallout 76's ground grids (FO76-GROUND-CLI); drawn by
    ///     <c>render world-terrain</c> alone (<c>render world</c> refuses it with a stated reason).
    /// </summary>
    internal const string ViewPerspective = "perspective";

    /// <summary>Creates the same syntax on all platforms without opening sources or starting graphics.</summary>
    /// <returns>A Windows native capture command; valid portable requests return status two without file access.</returns>
    internal static Command Create() => Create(includeReferences: false);

    /// <summary>Creates native world capture with terrain and the viewer's placed-object/actor pipeline.</summary>
    internal static Command CreateWorld() => Create(includeReferences: true);

    private static Command Create(bool includeReferences)
    {
        var command = new Command(includeReferences ? "world" : "world-terrain",
            CliText.Get(includeReferences ? "Cli_WorldNative_Help" : "Cli_WorldTerrain_Help"));
        var input = new Argument<string>("input") { Description = CliText.Get("Cli_WorldTerrain_Input") };
        var output = new Option<string>("-o", "--output") { Required = true, Description = CliText.Get("Cli_WorldPreview_Output") };
        var world = new Option<string>("-w", "--worldspace") { Required = true, Description = CliText.Get("Cli_WorldPreview_World") };
        var x = new Option<int>("--x") { Required = true, Description = CliText.Get("Cli_WorldPreview_X") };
        var y = new Option<int>("--y") { Required = true, Description = CliText.Get("Cli_WorldPreview_Y") };
        var cells = new Option<int>("--cells") { DefaultValueFactory = _ => 4, Description = CliText.Get("Cli_WorldTerrain_Cells") };
        var size = new Option<int>("--size") { DefaultValueFactory = _ => 1024, Description = CliText.Get("Cli_WorldTerrain_Size") };
        var water = new Option<bool>("--water") { Description = CliText.Get("Cli_WorldTerrain_Water") };
        var hour = new Option<float?>("--hour") { Description = CliText.Get("Cli_WorldTerrain_Hour") };
        var weather = new Option<string?>("--weather") { Description = CliText.Get("Cli_WorldTerrain_Weather") };
        var imageSpace = new Option<string>("--imagespace")
        {
            DefaultValueFactory = _ => "none", Description = CliText.Get("Cli_WorldTerrain_ImageSpace")
        };
        var textures = new Option<string[]>("--textures-archive", "--textures-bsa")
        {
            AllowMultipleArgumentsPerToken = true,
            Arity = ArgumentArity.OneOrMore,
            Description = CliText.Get("Cli_WorldTerrain_Textures")
        };
        var loadOrder = LoadOrderOptions.CreateOption();
        var meshes = new Option<string[]>("--meshes-archive", "--meshes-bsa")
        {
            AllowMultipleArgumentsPerToken = true, Arity = ArgumentArity.OneOrMore,
            Description = CliText.Get("Cli_WorldNative_Meshes")
        };
        var allowMissing = LoadOrderOptions.CreateAllowMissingMastersOption();
        // The Performance preset the capture draws with (design PERF-PRESETS 2.4): faithful by default, which never
        // reads the app's settings; "full" and "defaults" were never shipped and are refused by the parser.
        var detail = new Option<string>("--detail")
        {
            DefaultValueFactory = _ => DetailFaithful, Description = CliText.Get("Cli_WorldTerrain_Detail")
        };
        detail.AcceptOnlyFromAmong(DetailFaithful, DetailPerformance, DetailQuality, DetailSaved);
        // FO76-GROUND-CLI design D1 and fix BEH-1: on both commands, orthographic by default, so every existing command
        // line behaves as it did; perspective is drawn by world-terrain and refused by world (ValidateView).
        var view = new Option<string>("--view")
        {
            DefaultValueFactory = _ => ViewOrthographic,
            Description = CliText.Get("Cli_WorldTerrain_View")
        };
        view.AcceptOnlyFromAmong(ViewOrthographic, ViewPerspective);
        command.Arguments.Add(input);
        foreach (var option in new Option[] { output, world, x, y, cells, size, water, hour, weather, imageSpace, textures, loadOrder, allowMissing, detail })
        {
            command.Options.Add(option);
        }
        if (includeReferences) { command.Options.Add(meshes); }
        // Both commands take --view, so that render world refuses perspective with a stated reason (ValidateView).
        command.Options.Add(view);

        command.SetAction((parsed, token) =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                ArgumentException.ThrowIfNullOrWhiteSpace(parsed.GetValue(imageSpace));
                ValidateOptions(parsed.GetValue(world)!, parsed.GetValue(x), parsed.GetValue(y), parsed.GetValue(cells),
                    parsed.GetValue(size), parsed.GetValue(output)!, parsed.GetValue(loadOrder), parsed.GetValue(allowMissing),
                    parsed.GetValue(hour), parsed.GetValue(weather));
                var detailMode = ParseDetailMode(parsed.GetValue(detail)!);
                // Refused before any source or destination access (exit 1), as ValidateOptions refuses.
                var captureView = ParseView(parsed.GetValue(view)!);
                ValidateView(captureView, includeReferences, parsed.GetValue(water), parsed.GetValue(hour),
                    parsed.GetValue(weather), parsed.GetValue(loadOrder));
#if WINDOWS_GUI
                return RunAsync(parsed.GetValue(input)!, parsed.GetValue(output)!, parsed.GetValue(world)!,
                    parsed.GetValue(x), parsed.GetValue(y), parsed.GetValue(cells), parsed.GetValue(size),
                    parsed.GetValue(textures), parsed.GetValue(loadOrder), parsed.GetValue(allowMissing),
                    parsed.GetValue(imageSpace)!, token, includeReferences,
                    includeReferences ? parsed.GetValue(meshes) : null, parsed.GetValue(water),
                    parsed.GetValue(hour), parsed.GetValue(weather), captureView,
                    detailMode, new FileViewerDetailSettingsSource());
#else
                _ = detailMode;
                _ = captureView;
                Console.Error.WriteLine(CliText.Get("Cli_WorldTerrain_Unavailable"));
                return Task.FromResult(2);
#endif
            }
            catch (OperationCanceledException) { return Task.FromResult(130); }
            catch (ArgumentException failure)
            {
                Console.Error.WriteLine("render " + command.Name + ": " + failure.Message);
                return Task.FromResult(1);
            }
        });
        return command;
    }

    /// <summary>Checks numeric and syntactic admission before any source or destination file access.</summary>
    /// <param name="selector">Explicit unique world selector, resolved after source loading.</param>
    /// <param name="x">Requested minimum cell X.</param>
    /// <param name="y">Requested minimum cell Y.</param>
    /// <param name="cells">One to thirty-two cells per side.</param>
    /// <param name="imageSize">Square output width and height, from 64 through 4096 pixels.</param>
    /// <param name="output">Destination spelling, which must end in .png.</param>
    /// <param name="loadOrder">Existing explicit load-order specifications, if supplied.</param>
    /// <param name="allowMissing">Whether missing masters may be retained by an explicit order.</param>
    /// <param name="hour">The optional --hour lighting request, a finite game hour in [0, 24).</param>
    /// <param name="weather">The optional --weather selector, which requires --hour.</param>
    /// <exception cref="ArgumentException">The request cannot be admitted without changing its stated bounds or source policy.</exception>
    internal static void ValidateOptions(string selector, int x, int y, int cells, int imageSize, string output,
        string[]? loadOrder = null, bool allowMissing = false, float? hour = null, string? weather = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(selector);
        WorldPreviewCommand.ValidateRegion(x, y, cells);
        // The one-cell texture halo can itself consult a neighbor during native cache preparation.
        if ((long)x - 2 < int.MinValue || (long)y - 2 < int.MinValue ||
            (long)x + cells + 1 > int.MaxValue || (long)y + cells + 1 > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(cells), "Native terrain requires two cells of coordinate margin for neighbor textures.");
        }
        if (imageSize is < 64 or > 4096)
        {
            throw new ArgumentOutOfRangeException(nameof(imageSize), "Native terrain output must be 64–4096 pixels per side.");
        }
        if (!string.Equals(Path.GetExtension(output), ".png", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException("The terrain output must be a new .png file.", nameof(output));
        }
        if (allowMissing && loadOrder is not { Length: > 0 })
        {
            throw new ArgumentException("--allow-missing-masters requires --load-order.");
        }
        if (weather is not null)
        {
            if (hour is null) { throw new ArgumentException("--weather requires --hour."); }
            ArgumentException.ThrowIfNullOrWhiteSpace(weather);
        }
        if (hour is { } requestedHour) { WorldAtmosphereCaptureContext.ValidateHour(requestedHour); }
    }

    /// <summary>
    ///     Maps a <c>--detail</c> value to the detail mode (design PERF-PRESETS 4): <c>faithful</c> is
    ///     <see cref="DetailMode.Defaults" /> (Faithful with no row changed), <c>performance</c> and <c>quality</c> those
    ///     presets, <c>saved</c> the app's saved choices. The parser admits only these four words.
    /// </summary>
    /// <param name="value">The parsed <c>--detail</c> value.</param>
    /// <returns>The mode.</returns>
    /// <exception cref="ArgumentException"><paramref name="value" /> is none of the four words.</exception>
    internal static DetailMode ParseDetailMode(string value)
    {
        return value switch
        {
            DetailFaithful => DetailMode.Defaults,
            DetailPerformance => DetailMode.Performance,
            DetailQuality => DetailMode.Quality,
            DetailSaved => DetailMode.Saved,
            _ => throw new ArgumentException(
                $"--detail must be faithful, performance, quality or saved, not '{value}'.", nameof(value))
        };
    }

    /// <summary>
    ///     Maps a <c>--view</c> value to the kind of frame (FO76-GROUND-CLI design D1): <c>orthographic</c> is
    ///     <see cref="DetailView.Orthographic" /> (today's capture), <c>perspective</c> is
    ///     <see cref="DetailView.Perspective" /> (one frame of Fallout 76's ground grids). The parser admits only these
    ///     two words.
    /// </summary>
    /// <param name="value">The parsed <c>--view</c> value.</param>
    /// <returns>The view.</returns>
    /// <exception cref="ArgumentException"><paramref name="value" /> is neither word.</exception>
    internal static DetailView ParseView(string value)
    {
        return value switch
        {
            ViewOrthographic => DetailView.Orthographic,
            ViewPerspective => DetailView.Perspective,
            _ => throw new ArgumentException(CliText.Format("Cli_WorldTerrain_ViewUnknown", value), nameof(value))
        };
    }

    /// <summary>
    ///     Refuses what the ground grids' perspective frame cannot honor, before any source or destination access (an
    ///     invalid option combination, exit 1, as <see cref="ValidateOptions" /> refuses): <c>render world</c> itself
    ///     (placed objects; Cli_WorldNative_ViewRefused), then <c>--water</c>, <c>--hour</c>, <c>--weather</c> and
    ///     <c>--load-order</c> (the standalone Fallout 76 master is the only source the command admits for it), the
    ///     first one present named. The orthographic view admits everything as today, on both commands.
    /// </summary>
    /// <param name="view">The parsed view.</param>
    /// <param name="includeReferences">Whether this is <c>render world</c> (placed objects).</param>
    /// <param name="includeWater">Whether <c>--water</c> was given.</param>
    /// <param name="hour">The <c>--hour</c> value, if any.</param>
    /// <param name="weather">The <c>--weather</c> value, if any.</param>
    /// <param name="loadOrder">The <c>--load-order</c> specifications, if any.</param>
    /// <exception cref="ArgumentException">The perspective view was asked for on render world or with one of the four
    ///     options.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="view" /> is neither view.</exception>
    internal static void ValidateView(DetailView view, bool includeReferences, bool includeWater, float? hour,
        string? weather, string[]? loadOrder)
    {
        if (view is not (DetailView.Orthographic or DetailView.Perspective))
        {
            throw new ArgumentOutOfRangeException(nameof(view), view, null);
        }

        if (view == DetailView.Orthographic)
        {
            return;
        }

        if (includeReferences)
        {
            throw new ArgumentException(CliText.Get("Cli_WorldNative_ViewRefused"));
        }

        if (includeWater)
        {
            throw new ArgumentException(CliText.Format("Cli_WorldTerrain_ViewRefused", "--water"));
        }

        if (hour is not null)
        {
            throw new ArgumentException(CliText.Format("Cli_WorldTerrain_ViewRefused", "--hour"));
        }

        if (weather is not null)
        {
            throw new ArgumentException(CliText.Format("Cli_WorldTerrain_ViewRefused", "--weather"));
        }

        if (loadOrder is { Length: > 0 })
        {
            throw new ArgumentException(CliText.Format("Cli_WorldTerrain_ViewRefused", "--load-order"));
        }
    }

    /// <summary>
    ///     Resolves the Performance values a capture draws with and prints in its receipt, once per run. Only
    ///     <see cref="DetailMode.Saved" /> reads <paramref name="savedSettings" />; every other mode starts from
    ///     <c>new ViewerDetailSettings()</c>, which the resolver replaces with the mode's preset, so the default capture
    ///     never reads the app's file and resolves exactly as P1's capture did. Resolved for an orthographic capture
    ///     (<see cref="DetailView.Orthographic" />, design PERF-P3B 4.4): the View rows do not apply, so the receipt
    ///     prints them at Faithful's value with <c>applies=false</c>. <c>--view perspective</c> (FO76-GROUND-CLI design
    ///     D1) passes <see cref="DetailView.Perspective" />: the View rows and Ground detail apply, as in the 3D view.
    /// </summary>
    /// <param name="mode">The parsed <c>--detail</c> mode.</param>
    /// <param name="game">The game being captured.</param>
    /// <param name="savedSettings">The saved settings (production: the app's file, read-only; tests: in memory).</param>
    /// <param name="warn">Receives a warning line of the saved-settings read (the command line: standard error).</param>
    /// <param name="view">The kind of frame; <see cref="DetailView.Orthographic" />, today's, by default.</param>
    /// <returns>The resolved values.</returns>
    internal static ResolvedViewerDetail ResolveDetail(DetailMode mode, BethesdaGame game,
        IViewerDetailSettingsSource savedSettings, Action<string> warn, DetailView view = DetailView.Orthographic)
    {
        ArgumentNullException.ThrowIfNull(savedSettings);
        ArgumentNullException.ThrowIfNull(warn);
        var settings = mode == DetailMode.Saved ? savedSettings.Read(warn) : new ViewerDetailSettings();
        return ViewerDetailResolver.Resolve(
            settings, mode, game, BethesdaMultitool.Core.EnvironmentVariables.Get, view);
    }

    /// <summary>
    ///     Translates a plugin-qualified <c>--weather</c> FormID (plugin:FormID) into the selected load order's
    ///     namespace, as <c>--imagespace</c> and the world selector are; a bare FormID is already in that namespace
    ///     and an EditorID stays unchanged, matched among the retained WTHR records.
    /// </summary>
    /// <param name="selector">The --weather value, or null.</param>
    /// <param name="resolveTarget">The load order's target resolver, or null without an explicit load order.</param>
    /// <returns>The selector in the selected source's namespace.</returns>
    internal static string? TranslateWeatherSelector(string? selector, Func<string, uint>? resolveTarget)
    {
        return selector is not null && resolveTarget is not null && selector.LastIndexOf(':') > 0
            ? $"0x{resolveTarget(selector):X8}"
            : selector;
    }

    /// <summary>Uses the established discovery policy or only the explicitly ordered texture archives.</summary>
    /// <param name="input">Primary semantic source path for discovery.</param>
    /// <param name="selectedPaths">The selected plugin paths in their existing source order.</param>
    /// <param name="explicitArchives">User-declared texture archives; when supplied, discovery is not performed.</param>
    /// <param name="token">Cancellation before discovery or each explicit archive admission.</param>
    /// <returns>An immutable BMT asset plan; it does not claim verified engine activation or priority.</returns>
    /// <exception cref="FileNotFoundException">An explicitly named archive is absent or is a directory.</exception>
    internal static AssetSourcePlan ResolveTexturePlan(string input, IEnumerable<string>? selectedPaths,
        string[]? explicitArchives, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (explicitArchives is not { Length: > 0 })
        {
            return AssetSourceDiscovery.Discover(input, selectedPaths, includeLooseFiles: true,
                cancellationToken: token).TexturePlan!;
        }
        var mounts = new List<AssetMount>();
        foreach (var path in explicitArchives)
        {
            token.ThrowIfCancellationRequested();
            if (!File.Exists(path)) { throw new FileNotFoundException("Explicit asset archive was not found.", path); }
            mounts.Add(new(Path.GetFullPath(path), AssetMountKind.Archive, "explicit", path));
        }
        return new(mounts);
    }

    /// <summary>Identifies games whose world capture can retain a standalone source instead of composing an explicit order.</summary>
    /// <param name="game">The game detected from the source header and name.</param>
    /// <returns>True only for Oblivion, Fallout 4 and Fallout 76; full source admission still follows loading.</returns>
    internal static bool SupportsStandaloneWorldSource(BethesdaGame game) =>
        game is BethesdaGame.Oblivion or BethesdaGame.Fallout4 or BethesdaGame.Fallout76;

    /// <summary>Validates a standalone PC Fallout 4 full master before terrain and actor catalog preparation.</summary>
    /// <param name="source">The live semantic source retained by the capture.</param>
    /// <param name="token">Cancellation before and after bounded header validation.</param>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="NotSupportedException">The source is not a PC Fallout 4 full master without dependencies.</exception>
    /// <exception cref="InvalidDataException">The retained header mapping is unavailable or malformed.</exception>
    /// <exception cref="OperationCanceledException">Validation was cancelled.</exception>
    /// <remarks>No record composition, actor preparation or ownership transfer occurs.</remarks>
    internal static void ValidateStandaloneFallout4Source(UnifiedAnalysisResult source, CancellationToken token) =>
        ValidateStandaloneCreationSource(source, BethesdaGame.Fallout4, "Fallout 4", token);

    /// <summary>Validates a standalone PC Fallout 76 full master before terrain and actor catalog preparation.</summary>
    /// <param name="source">The live semantic source retained by the capture.</param>
    /// <param name="token">Cancellation before and after bounded header validation.</param>
    /// <exception cref="NotSupportedException">The source is not a PC Fallout 76 full master without dependencies.</exception>
    /// <exception cref="InvalidDataException">The retained header mapping is unavailable or malformed.</exception>
    /// <remarks>BTD attachment is validated per requested terrain cell before native resources are allocated.</remarks>
    internal static void ValidateStandaloneFallout76Source(UnifiedAnalysisResult source, CancellationToken token) =>
        ValidateStandaloneCreationSource(source, BethesdaGame.Fallout76, "Fallout 76", token);

    /// <summary>Validates the existing 24-byte standalone master layout while borrowing the retained source mapping.</summary>
    private static void ValidateStandaloneCreationSource(UnifiedAnalysisResult source, BethesdaGame game, string gameName, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        token.ThrowIfCancellationRequested();
        var scan = source.RawResult?.EsmRecords;
        if (source.FileType != AnalysisFileType.EsmFile || source.Records.Game != game
            || scan is null || scan.Game != game || scan.PluginMasterCount != 0
            || scan.IsTes3 || scan.MainRecords.Any(record => record.IsBigEndian || record.HeaderSize != 24))
        {
            throw new NotSupportedException($"Standalone {gameName} world capture requires a PC master with no MAST dependencies.");
        }
        var accessor = source.Accessor ?? throw new InvalidDataException($"The {gameName} source mapping is unavailable.");
        // A mapped view may include page padding beyond the source file.
        var sourceLength = Math.Min(source.RawResult!.FileSize, accessor.Capacity);
        var prefix = new byte[30];
        if (sourceLength < prefix.Length || accessor.ReadArray(0, prefix, 0, prefix.Length) != prefix.Length)
            throw new InvalidDataException($"Truncated {gameName} file header.");
        if (!prefix.AsSpan(0, 4).SequenceEqual("TES4"u8)
            || !prefix.AsSpan(24, 4).SequenceEqual("HEDR"u8))
            throw new NotSupportedException($"Standalone {gameName} world capture requires the PC 24-byte record layout.");
        var size = BinaryPrimitives.ReadUInt32LittleEndian(prefix.AsSpan(4));
        if (size < 18 || size > 64 * 1024 * 1024 || size + 24L > sourceLength)
            throw new InvalidDataException($"Invalid or truncated {gameName} header payload.");
        var payload = new byte[(int)size];
        if (accessor.ReadArray(24, payload, 0, payload.Length) != payload.Length)
            throw new InvalidDataException($"Truncated {gameName} header payload.");
        var malformed = false;
        var fields = EsmParser.ParseSubrecords(payload, diagnostic: _ => malformed = true);
        if (malformed || fields.Count(field => field.Signature == "HEDR") != 1
            || fields[0].Signature != "HEDR" || fields[0].Data.Length != 12)
            throw new InvalidDataException($"Malformed {gameName} header subrecords.");
        if ((BinaryPrimitives.ReadUInt32LittleEndian(prefix.AsSpan(8)) & 0x201) != 1
            || fields.Any(field => field.Signature == "MAST"))
            throw new NotSupportedException($"Standalone {gameName} world capture requires a full master with no MAST dependencies.");
        token.ThrowIfCancellationRequested();
    }


    /// <summary>Uses the admitted standalone source to resolve authored actors for placed references.</summary>
    /// <param name="source">The retained standalone semantic source, never disposed or transferred here.</param>
    /// <param name="token">Cancellation during source admission and catalog preparation.</param>
    /// <returns>The actor catalog, or null for a Fallout master without eligible NPC records.</returns>
    internal static WorldActorCatalog? CreateStandaloneWorldActors(UnifiedAnalysisResult source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        token.ThrowIfCancellationRequested();
        switch (source.Records.Game)
        {
            case BethesdaGame.Fallout4:
                ValidateStandaloneFallout4Source(source, token);
                break;
            case BethesdaGame.Fallout76:
                ValidateStandaloneFallout76Source(source, token);
                break;
            default:
                return CreateStandaloneOblivionActors(source, token);
        }
        return StandaloneFalloutWorldActors.TryCreate(source.FilePath, source.RawResult.EsmRecords!, token);
    }

    /// <summary>Refuses FO76 water until that capture path has independent qualification.</summary>
    /// <param name="game">The loaded source game.</param>
    /// <param name="includeWater">Whether the caller requested --water.</param>
    /// <exception cref="NotSupportedException">FO76 water was requested.</exception>
    internal static void ValidateWaterSupport(BethesdaGame game, bool includeWater)
    {
        if (game == BethesdaGame.Fallout76 && includeWater)
        {
            throw new NotSupportedException("Fallout 76 native capture supports near terrain, placed geometry and supported authored actors; --water is not supported.");
        }
    }

    /// <summary>Builds physical actor winners for a standalone PC Oblivion master without recomposing its terrain.</summary>
    /// <param name="source">The live semantic source whose records and mapping remain owned by the capture.</param>
    /// <param name="token">Cooperative cancellation of header validation, record indexing and actor preparation.</param>
    /// <returns>An actor catalog with exact source paths and record offsets; no ownership is transferred.</returns>
    /// <exception cref="NotSupportedException">The source is not a little-endian Oblivion master with no dependencies.</exception>
    /// <exception cref="ArgumentNullException">The source is null.</exception>
    /// <exception cref="InvalidDataException">The header is malformed, its mapping is unavailable, or an appearance record names an unavailable source slot.</exception>
    /// <exception cref="OperationCanceledException">Preparation was cancelled.</exception>
    /// <remarks>
    ///     Preparation covers the whole plugin, regardless of the requested cell bounds. It indexes all scanned
    ///     records, then the selected resolver rereads, scans and hashes the source and retains detached appearance
    ///     data. Reads and hashing cost O(file bytes); record indices and decoded appearance data require additional
    ///     storage. Cancellation is checked between stages and records, but cannot interrupt synchronous reads or hashing.
    /// </remarks>
    internal static WorldActorCatalog CreateStandaloneOblivionActors(UnifiedAnalysisResult source, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(source);
        token.ThrowIfCancellationRequested();
        var scan = source.RawResult?.EsmRecords;
        if (source.FileType != AnalysisFileType.EsmFile || source.Records.Game != BethesdaGame.Oblivion
            || scan is null || scan.Game != BethesdaGame.Oblivion || scan.PluginMasterCount != 0
            || scan.IsTes3 || scan.MainRecords.Any(record => record.IsBigEndian || record.HeaderSize != 20))
        {
            throw new NotSupportedException("Standalone native world capture requires a PC Oblivion master with no MAST dependencies.");
        }
        var accessor = source.Accessor ?? throw new InvalidDataException("The Oblivion source mapping is unavailable.");
        var prefix = new byte[26];
        if (accessor.Capacity < prefix.Length || accessor.ReadArray(0, prefix, 0, prefix.Length) != prefix.Length)
            throw new InvalidDataException("Truncated Oblivion file header.");
        if (!prefix.AsSpan(0, 4).SequenceEqual("TES4"u8)
            || PluginFormat.Detect(prefix).RecordHeaderSize != 20)
            throw new NotSupportedException("Standalone native world capture requires the PC Oblivion record layout.");
        var size = BinaryPrimitives.ReadUInt32LittleEndian(prefix.AsSpan(4));
        if (size < 18 || size > 64 * 1024 * 1024 || size + 20L > accessor.Capacity)
            throw new InvalidDataException("Invalid or truncated Oblivion header payload.");
        var payload = new byte[(int)size];
        if (accessor.ReadArray(20, payload, 0, payload.Length) != payload.Length)
            throw new InvalidDataException("Truncated Oblivion header payload.");
        var malformed = false;
        var fields = EsmParser.ParseSubrecords(payload, diagnostic: _ => malformed = true);
        if (malformed || fields.Count(field => field.Signature == "HEDR") != 1
            || fields[0].Signature != "HEDR" || fields[0].Data.Length != 12)
            throw new InvalidDataException("Malformed Oblivion header subrecords.");
        if ((BinaryPrimitives.ReadUInt32LittleEndian(prefix.AsSpan(8)) & 0x201) != 1
            || fields.Any(field => field.Signature == "MAST"))
            throw new NotSupportedException("Standalone native world capture requires a full Oblivion master with no MAST dependencies.");
        token.ThrowIfCancellationRequested();
        // The existing order validates the on-disk header again. Complete must not run here: it
        // would rebuild LAND inheritance using rules that do not cover Oblivion's WNAM semantics.
        var order = PluginLoadOrder.Create([source.FilePath], false, PluginLoadOrder.ReadMasters);
        var entry = order.Entries[0];
        var editorIds = scan.EditorIds.GroupBy(record => record.Offset)
            .ToDictionary(group => group.Key, group => group.Last().Name);
        var versions = new List<LoadOrderRecordVersion>();
        foreach (var record in scan.MainRecords)
        {
            token.ThrowIfCancellationRequested();
            if (record.FormId == 0) continue;
            var id = order.Map(entry.Path, record.FormId);
            if (id.WasClamped && NpcAppearanceIndexBuilder.IsAppearanceRecord(record.RecordType, BethesdaGame.Oblivion))
                throw new InvalidDataException("A standalone Oblivion appearance record names an unavailable source slot.");
            // Original Oblivion masters contain unrelated REFR source-slot outliers. Retain
            // their identities and clamp evidence so an alias still excludes an ambiguous actor.
            versions.Add(new(entry.Name, entry.Path, record.FormId, id.LoadOrderFormId,
                record.RecordType, editorIds.GetValueOrDefault(record.Offset), record.Flags, record.Offset, id.WasClamped));
        }
        var index = LoadOrderRecordIndex.Create(order, versions);
        // The selected resolver supplies Sources; the standalone resolver's StoredOwners alone
        // cannot establish world actors. Its decoded appearance values are detached from the map.
        return new WorldActorCatalog(NpcAppearanceResolver.Build(order, index, token), cancellationToken: token);
    }

#if WINDOWS_GUI
    /// <summary>Retains semantic-source ownership through native preparation, capture and fenced retirement.</summary>
    /// <param name="input">Primary original plugin source.</param>
    /// <param name="output">New PNG destination.</param>
    /// <param name="selector">Explicit world identity in the selected record namespace.</param>
    /// <param name="x">Requested minimum cell X.</param>
    /// <param name="y">Requested minimum cell Y.</param>
    /// <param name="cells">Requested square extent, excluding texture context.</param>
    /// <param name="imageSize">Square output resolution.</param>
    /// <param name="textureArchives">Explicit ordered texture archives, or null for established discovery.</param>
    /// <param name="loadOrder">Existing explicit load-order specifications, or null for a standalone source.</param>
    /// <param name="allowMissing">Whether the explicit order permits missing masters.</param>
    /// <param name="imageSpaceSelector">None, automatic, or an exact IMGS identity.</param>
    /// <param name="token">Cancellation during source loading, native work and publication.</param>
    /// <param name="includeReferences">Whether this is the world command, which includes placed geometry.</param>
    /// <param name="meshArchives">Explicit ordered mesh archives, or null for established discovery.</param>
    /// <param name="includeWater">Explicitly includes CELL water using the native orthographic export policy.</param>
    /// <param name="hour">Optional --hour: lights the capture with the viewer's atmosphere at that hour.</param>
    /// <param name="weatherSelector">Optional --weather: the WTHR that replaces the climate default.</param>
    /// <param name="view">
    ///     The --view frame: <see cref="DetailView.Orthographic" /> (today's capture) or, for world-terrain,
    ///     <see cref="DetailView.Perspective" /> (one frame of Fallout 76's ground grids,
    ///     <see cref="RunGridsAsync" />).
    /// </param>
    /// <param name="detailMode">The --detail mode; resolved once per run and printed as the receipt line.</param>
    /// <param name="detailSettings">The saved settings, read only under --detail saved.</param>
    /// <returns>Zero for a published PNG, one for failure, two for unsupported input and 130 for cancellation.</returns>
    private static async Task<int> RunAsync(string input, string output, string selector, int x, int y, int cells,
        int imageSize, string[]? textureArchives, string[]? loadOrder, bool allowMissing,
        string imageSpaceSelector, CancellationToken token, bool includeReferences, string[]? meshArchives, bool includeWater,
        float? hour, string? weatherSelector, DetailView view, DetailMode detailMode,
        IViewerDetailSettingsSource detailSettings)
    {
        UnifiedAnalysisResult? loaded = null;
        try
        {
            token.ThrowIfCancellationRequested();
            WorldPreviewCommand.ValidateDestination(output);
            var standaloneWorld = includeReferences && loadOrder is not { Length: > 0 }
                && SupportsStandaloneWorldSource(GameDetector.DetectFromFile(input).Game);
            var selected = await SelectedViewCli.LoadAsync(input,
                includeReferences && !standaloneWorld && loadOrder is not { Length: > 0 }
                    ? [Path.GetFullPath(input)] : loadOrder,
                allowMissing, token);
            if (selected is null)
            {
                loaded = await CliSemanticLoader.TryLoadAsync(input, CliText.Get("Cli_WorldTerrain_Loading"),
                    new SemanticFileLoadOptions { FileType = AnalysisFileType.EsmFile }, token);
            }
            token.ThrowIfCancellationRequested();
            var records = selected?.Records ?? loaded?.Records;
            if (records is null) { return 1; }
            ValidateWaterSupport(records.Game, includeWater);
            if (!includeReferences && selected is null && records.Game == BethesdaGame.Fallout76)
            {
                ValidateStandaloneFallout76Source(loaded!, token);
            }
            if (view == DetailView.Perspective)
            {
                // FO76-GROUND-CLI: the grids are Fallout 76's alone (exit 2 before any native work), from the
                // standalone master validated above; the source's ownership moves to the grids' run.
                if (records.Game != BethesdaGame.Fallout76 || selected is not null || loaded is null)
                {
                    throw new NotSupportedException(CliText.Format("Cli_WorldTerrain_GridsGame", records.Game));
                }
                var gridsSource = loaded;
                loaded = null;
                return await RunGridsAsync(gridsSource, records, input, output, selector, x, y, cells, imageSize,
                    textureArchives, imageSpaceSelector, detailMode, detailSettings, token);
            }
            // One resolution per run: the placed-object pass draws with it and the receipt line prints it.
            var detail = ResolveDetail(detailMode, records.Game, detailSettings, Console.Error.WriteLine);
            var exactSelector = selected is null ? selector : $"0x{selected.Index.ResolveTarget(selector, selected.Order):X8}";
            var world = WorldPreviewCommand.SelectWorld(records, exactSelector);
            var terrainWorld = includeReferences ? world with { Cells = world.Cells.Where(cell => !cell.IsPersistentCell).ToList() } : world;
            var region = WorldPreviewCommand.SelectRegion(terrainWorld, x, y, cells, token, padding: 1);
            var sources = selected?.Order.Entries.Select(entry => entry.Path).ToArray() ?? [Path.GetFullPath(input)];
            var texturePlan = ResolveTexturePlan(input, sources, textureArchives, token);
            var landTextures = records.LandTextures.ToDictionary(record => record.FormId);
            var textureSets = records.TextureSets.ToDictionary(record => record.FormId);
            if (selected is not null && !string.Equals(imageSpaceSelector, "none", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(imageSpaceSelector, "automatic", StringComparison.OrdinalIgnoreCase))
            {
                imageSpaceSelector = $"0x{selected.Index.ResolveTarget(imageSpaceSelector, selected.Order):X8}";
            }
            if (selected is not null)
            {
                var loadOrderIndex = selected.Index;
                var selectedOrder = selected.Order;
                weatherSelector = TranslateWeatherSelector(weatherSelector,
                    target => loadOrderIndex.ResolveTarget(target, selectedOrder));
            }
            var imageSpaceContext = new WorldTerrainImageSpaceContext(records.Game, world, records.Worldspaces,
                records.ImageSpaces, imageSpaceSelector)
            {
                Climates = records.Climate, Weathers = records.Weather, Modifiers = records.ImageSpaceModifiers,
                GameSettings = records.GameSettings,
                GameHour = hour ?? WorldTerrainImageSpaceContext.PreviewGameHour, WeatherSelector = weatherSelector
            };
            // Admitted before any native work: an unsupported game exits 2, a missing climate or weather exits 1.
            var atmosphere = hour is { } litHour
                ? WorldAtmosphereCaptureContext.Create(imageSpaceContext, litHour, records.GameSettings)
                : null;
            var waterContext = includeWater ? new WorldWaterCaptureContext(records.Game, world, records.Worldspaces,
                records.Water.ToDictionary(record => record.FormId), region, x, y, cells, token) : null;
            WorldReferenceCaptureContext? references = null;
            if (includeReferences)
            {
                WorldActorCatalog? actors;
                if (selected is not null)
                    actors = new WorldActorCatalog(NpcAppearanceResolver.Build(selected.Order, selected.Index, token), selected, token);
                else
                    actors = CreateStandaloneWorldActors(loaded!, token);
                var meshPlan = meshArchives is { Length: > 0 }
                    ? ResolveTexturePlan(input, sources, meshArchives, token)
                    : AssetSourceDiscovery.Discover(input, sources, includeLooseFiles: true, cancellationToken: token).MeshPlan!;
                references = new(WorldMapOverlayBuilder.BuildCaptureCache(records, world, actors), input, meshPlan,
                    texturePlan, SpeedTreeRecordSource.BuildLeafTextureMap(records), SpeedTreeRecordSource.BuildDimmingMap(records),
                    // Capture = live renderer: Oblivion's flame table rides the same mesh cache (design OB-FIRE2).
                    records.Game == BethesdaMultitool.Core.Games.BethesdaGame.Oblivion
                        ? BethesdaMultitool.Core.Formats.Nif.Rendering.Effects.OblivionFlameForms.Build(records)
                        : null)
                { Cells = WorldReferenceCaptureCells.Select(world, x, y, cells, token), Detail = detail };
            }
            // Capture owns this source even when initialization or retirement fails. Never dispose it twice.
            var transferredSource = loaded is null ? null : new WorldTerrainCaptureSourceLease(loaded);
            loaded = null;
            var captured = WorldTerrainNativeCapture12.Capture(region, records.Game, landTextures, textureSets,
                texturePlan, imageSize, x, y, cells, imageSpaceContext, transferredSource, token, references, waterContext,
                atmosphere) with { Detail = detail };
            token.ThrowIfCancellationRequested();
            await WorldPreviewCommand.SaveRgbaAsync(captured.Image.Pixels, captured.Image.Width, captured.Image.Height,
                output, token);
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_World", world.FormId.ToString("X8"), world.EditorId ?? world.FullName, records.Game));
            foreach (var source in sources) { Console.WriteLine(CliText.Format("Cli_WorldTerrain_Source", source)); }
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_Region", x, (long)x + cells - 1, y, (long)y + cells - 1, imageSize));
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_Result", captured.TerrainCells, captured.TerrainQuadrants,
                captured.TextureCount, captured.IsSoftwareAdapter ? "WARP" : "hardware"));
            // The detail receipt (design PERF-PRESETS 4): the same fields, in the same order, as the window capture's.
            // The orthographic capture has no draw distance, and its memory figures are not recorded in P2: null.
            Console.WriteLine(DetailReceipt.Line(captured.Detail ?? detail, renderDistanceUnits: null,
                decodedCacheBytes: null, uploadRingBytes: null));
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_ImageSpaceResult", captured.ImageSpace.Source,
                captured.ImageSpace.FormId?.ToString("X8") ?? "-", captured.ImageSpace.EditorId ?? "-",
                captured.ImageSpace.FocusCellFormId?.ToString("X8") ?? "-", captured.ImageSpace.Settings.Mode,
                captured.ImageSpace.UsesBuiltInDefault));
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_WeatherGradeResult", captured.ImageSpace.WeatherSource,
                captured.ImageSpace.ClimateWorldFormId?.ToString("X8") ?? "-",
                captured.ImageSpace.ClimateFormId?.ToString("X8") ?? "-",
                captured.ImageSpace.WeatherFormId?.ToString("X8") ?? "-",
                captured.ImageSpace.WeatherEvaluation?.Telemetry ?? "-"));
            if (atmosphere is not null)
            {
                Console.WriteLine(CliText.Format("Cli_WorldTerrain_AtmosphereResult",
                    atmosphere.DescribeLighting(captured.ImageSpace)));
            }
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_TexturePolicy", texturePlan.Policy, texturePlan.Identity));
            foreach (var mount in texturePlan.Mounts) { Console.WriteLine(CliText.Format("Cli_WorldTerrain_TextureSource", mount.Kind, mount.Path)); }
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_TextureReads", captured.TextureReads.Count,
                captured.TextureReads.Count(receipt => receipt.Status == AssetSelectionStatus.Selected)));
            foreach (var receipt in captured.TextureReads.DistinctBy(receipt => (receipt.RequestedPath, receipt.Status,
                receipt.Selected, receipt.PayloadSha256)))
            {
                if (receipt.Selected is { } selectedTexture)
                {
                    Console.WriteLine(CliText.Format("Cli_WorldTerrain_TextureSelected", receipt.RequestedPath,
                        selectedTexture.SourcePath, selectedTexture.VirtualPath, selectedTexture.MountIndex,
                        selectedTexture.Occurrence, receipt.PayloadSha256 ?? "-"));
                }
                else
                {
                    Console.WriteLine(CliText.Format("Cli_WorldTerrain_TextureUnresolved", receipt.RequestedPath,
                        receipt.Status, string.Join("; ", receipt.Attempts.Select(attempt => $"{attempt.MountIndex}:{attempt.Status}"))));
                }
            }
            if (captured.References is { } objects)
            {
                Console.WriteLine(CliText.Format("Cli_WorldNative_Objects", objects.Drawn, objects.MissingModels.Count, objects.OmittedWaterMeshes));
                foreach (var path in objects.MissingModels) { Console.WriteLine(CliText.Format("Cli_WorldNative_Missing", path)); }
                foreach (var receipt in objects.Reads.Where(receipt => receipt.Selected is not null))
                {
                    var asset = receipt.Selected!;
                    Console.WriteLine(CliText.Format("Cli_WorldTerrain_TextureSelected", receipt.RequestedPath,
                        asset.SourcePath, asset.VirtualPath, asset.MountIndex, asset.Occurrence, receipt.PayloadSha256 ?? "-"));
                }
            }
            if (captured.Water is { } water)
            {
                Console.WriteLine(CliText.Format("Cli_WorldTerrain_WaterResult", water.AdmittedCells, water.DrawnCells,
                    water.TextureCount, water.Pipeline ?? "-", water.Technique ?? "-", water.Limitation ?? "-"));
            }
            Console.WriteLine(CliText.Get(records.Game == BethesdaGame.Fallout76
                ? includeReferences ? "Cli_WorldNative_Fallout76Scope" : "Cli_WorldTerrain_Fallout76Scope"
                : includeWater ? "Cli_WorldTerrain_WaterScope"
                : includeReferences ? "Cli_WorldNative_Scope" : "Cli_WorldTerrain_Scope"));
            if (includeReferences && records.Game == BethesdaGame.Fallout4)
            {
                Console.WriteLine(CliText.Get("Cli_WorldNative_PrecombinedReadScope"));
            }
            // With --hour the content line above still names what is drawn; this line replaces its lighting claim.
            if (atmosphere is not null) { Console.WriteLine(CliText.Get("Cli_WorldTerrain_LitScope")); }
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_Output", Path.GetFullPath(output)));
            return 0;
        }
        catch (OperationCanceledException) { return 130; }
        catch (NotSupportedException failure)
        {
            Console.Error.WriteLine((includeReferences ? "render world: " : "render world-terrain: ") + failure.Message);
            return 2;
        }
        catch (Exception failure) when (failure is not OutOfMemoryException and not StackOverflowException)
        {
            Console.Error.WriteLine((includeReferences ? "render world: " : "render world-terrain: ") + failure.Message);
            return 1;
        }
        finally { loaded?.Dispose(); }
    }

    /// <summary>
    ///     <c>--view perspective</c> (FO76-GROUND-CLI): one perspective frame of Fallout 76's ground grids through the
    ///     capture's windowless device (<see cref="WorldTerrainNativeCapture12.CaptureGrids" />), and its receipt. A
    ///     diagnostic of the grids, not a picture of the app window: fixed neutral lighting, no shadows, mirror,
    ///     atmosphere, fog, placed objects or water. The grids' inputs missing is a failure with its reason (exit 1);
    ///     the near ground is never drawn in their place. Exceptions reach <see cref="RunAsync" />'s handlers.
    /// </summary>
    /// <param name="source">The validated standalone master; owned here until the capture takes it.</param>
    /// <param name="records">Its records.</param>
    /// <param name="input">The plugin path; the grids' inputs are found through its folder's mesh archives.</param>
    /// <param name="output">New PNG destination.</param>
    /// <param name="selector">Explicit world identity.</param>
    /// <param name="x">The square's west cell.</param>
    /// <param name="y">The square's south cell.</param>
    /// <param name="cells">The square's side; its center is the camera's target.</param>
    /// <param name="imageSize">Square output resolution.</param>
    /// <param name="textureArchives">Explicit ordered texture archives, or null for established discovery.</param>
    /// <param name="imageSpaceSelector">None, automatic, or an exact IMGS identity, resolved at the target.</param>
    /// <param name="detailMode">The --detail mode, resolved for a perspective view.</param>
    /// <param name="detailSettings">The saved settings, read only under --detail saved.</param>
    /// <param name="token">Cancellation during preparation, native work and publication.</param>
    /// <returns>Zero for a published PNG; failures throw to the caller's handlers.</returns>
    private static async Task<int> RunGridsAsync(UnifiedAnalysisResult source, RecordCollection records, string input,
        string output, string selector, int x, int y, int cells, int imageSize, string[]? textureArchives,
        string imageSpaceSelector, DetailMode detailMode, IViewerDetailSettingsSource detailSettings,
        CancellationToken token)
    {
        UnifiedAnalysisResult? owned = source;
        try
        {
            // One resolution per run, for a perspective view: the draw distance and Ground detail apply.
            var detail = ResolveDetail(detailMode, records.Game, detailSettings, Console.Error.WriteLine,
                DetailView.Perspective);
            var level0Width = GroundDetail.Level0Width(detail);
            var renderDistanceUnits = TerrainClipmapCaptureCamera.RenderDistanceUnits(detail);
            var world = WorldPreviewCommand.SelectWorld(records, selector);
            // The square alone: the grids draw no near cell, so no texture context halo is selected.
            var region = WorldPreviewCommand.SelectRegion(world, x, y, cells, token);
            string[] sources = [Path.GetFullPath(input)];
            var texturePlan = ResolveTexturePlan(input, sources, textureArchives, token);
            var landTextures = records.LandTextures.ToDictionary(record => record.FormId);
            var textureSets = records.TextureSets.ToDictionary(record => record.FormId);
            var imageSpaceContext = new WorldTerrainImageSpaceContext(records.Game, world, records.Worldspaces,
                records.ImageSpaces, imageSpaceSelector)
            {
                Climates = records.Climate,
                Weathers = records.Weather,
                Modifiers = records.ImageSpaceModifiers,
                GameSettings = records.GameSettings
            };
            using var grids = TerrainClipmapCaptureSources.Locate(input, world.EditorId, token);
            if (!grids.IsFound)
            {
                throw new InvalidOperationException(CliText.Format("Cli_WorldTerrain_GridsAbsent", grids.Absence));
            }

            // The capture owns the source from here, even when it fails. Never dispose it twice.
            var transferredSource = owned is null ? null : new WorldTerrainCaptureSourceLease(owned);
            owned = null;
            var captured = WorldTerrainNativeCapture12.CaptureGrids(region, records.Game, landTextures, textureSets,
                texturePlan, imageSize, x, y, cells, imageSpaceContext, transferredSource, grids.BtdPath,
                grids.Index.Settings, level0Width, renderDistanceUnits, token) with
            {
                Detail = detail
            };
            token.ThrowIfCancellationRequested();
            var figures = captured.Grids ?? throw new InvalidOperationException(
                CliText.Get("Cli_WorldTerrain_GridsNoPixels"));
            await WorldPreviewCommand.SaveRgbaAsync(captured.Image.Pixels, captured.Image.Width,
                captured.Image.Height, output, token);
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_World", world.FormId.ToString("X8"),
                world.EditorId ?? world.FullName, records.Game));
            foreach (var path in sources)
            {
                Console.WriteLine(CliText.Format("Cli_WorldTerrain_Source", path));
            }

            Console.WriteLine(CliText.Format("Cli_WorldTerrain_GridsRegion", x, (long)x + cells - 1, y,
                (long)y + cells - 1, figures.Target.X, figures.Target.Y, figures.Target.Z, imageSize));
            // The detail receipt with the draw distance the frame's far plane took (the 3D view's conversion).
            Console.WriteLine(DetailReceipt.Line(captured.Detail ?? detail, renderDistanceUnits: renderDistanceUnits,
                decodedCacheBytes: null, uploadRingBytes: null));
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_ImageSpaceResult", captured.ImageSpace.Source,
                captured.ImageSpace.FormId?.ToString("X8") ?? "-", captured.ImageSpace.EditorId ?? "-",
                captured.ImageSpace.FocusCellFormId?.ToString("X8") ?? "-", captured.ImageSpace.Settings.Mode,
                captured.ImageSpace.UsesBuiltInDefault));
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_WeatherGradeResult", captured.ImageSpace.WeatherSource,
                captured.ImageSpace.ClimateWorldFormId?.ToString("X8") ?? "-",
                captured.ImageSpace.ClimateFormId?.ToString("X8") ?? "-",
                captured.ImageSpace.WeatherFormId?.ToString("X8") ?? "-",
                captured.ImageSpace.WeatherEvaluation?.Telemetry ?? "-"));
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_TexturePolicy", texturePlan.Policy,
                texturePlan.Identity));
            foreach (var mount in texturePlan.Mounts)
            {
                Console.WriteLine(CliText.Format("Cli_WorldTerrain_TextureSource", mount.Kind, mount.Path));
            }

            Console.WriteLine(CliText.Format("Cli_WorldTerrain_TextureReads", captured.TextureReads.Count,
                captured.TextureReads.Count(receipt => receipt.Status == AssetSelectionStatus.Selected)));
            foreach (var receipt in captured.TextureReads.DistinctBy(receipt => (receipt.RequestedPath,
                         receipt.Status, receipt.Selected, receipt.PayloadSha256)))
            {
                if (receipt.Selected is { } selectedTexture)
                {
                    Console.WriteLine(CliText.Format("Cli_WorldTerrain_TextureSelected", receipt.RequestedPath,
                        selectedTexture.SourcePath, selectedTexture.VirtualPath, selectedTexture.MountIndex,
                        selectedTexture.Occurrence, receipt.PayloadSha256 ?? "-"));
                }
                else
                {
                    var attempts = receipt.Attempts.Select(attempt => $"{attempt.MountIndex}:{attempt.Status}");
                    Console.WriteLine(CliText.Format("Cli_WorldTerrain_TextureUnresolved", receipt.RequestedPath,
                        receipt.Status, string.Join("; ", attempts)));
                }
            }

            var cut = figures.LastLiveCut;
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_GridsResult", figures.Level0Width,
                figures.DrawnLevelCount, cut.Level0, cut.Level1, cut.Level2, cut.Level3, cut.Level4, cut.Written,
                cut.Truncated, figures.FarPlane, figures.Reach, figures.Eye.X, figures.Eye.Y, figures.Eye.Z,
                figures.FramesRecorded, captured.IsSoftwareAdapter ? "WARP" : "hardware"));
            Console.WriteLine(CliText.Get("Cli_WorldTerrain_GridsScope"));
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_Output", Path.GetFullPath(output)));
            return 0;
        }
        finally
        {
            owned?.Dispose();
        }
    }
#endif
}
