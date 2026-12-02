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
                if (WindowsNativeCapture.Backend is { } native)
                {
                    return native.WorldTerrainAsync(parsed.GetValue(input)!, parsed.GetValue(output)!,
                        parsed.GetValue(world)!, parsed.GetValue(x), parsed.GetValue(y), parsed.GetValue(cells),
                        parsed.GetValue(size), parsed.GetValue(textures), parsed.GetValue(loadOrder),
                        parsed.GetValue(allowMissing), parsed.GetValue(imageSpace)!, includeReferences,
                        includeReferences ? parsed.GetValue(meshes) : null, parsed.GetValue(water),
                        parsed.GetValue(hour), parsed.GetValue(weather), captureView,
                        detailMode, new FileViewerDetailSettingsSource(), token);
                }

                _ = detailMode;
                _ = captureView;
                Console.Error.WriteLine(CliText.Get("Cli_WorldTerrain_Unavailable"));
                return Task.FromResult(2);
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

        // Morrowind's exterior sea is one lattice under the whole world (MorrowindExteriorSea), which the 3D view binds
        // and this capture does not yet; its cells carry no per-cell water to draw instead, so a capture would succeed
        // with no sea. Refused, stated, until the capture binds the sea.
        if (game == BethesdaGame.Morrowind && includeWater)
        {
            throw new NotSupportedException("Morrowind native capture does not draw the exterior sea yet; --water is not supported.");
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
}
