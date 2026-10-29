// SPDX-License-Identifier: 0BSD
using System.CommandLine;
using BethesdaMultitool.CLI.Commands.Analysis;
using BethesdaMultitool.Core.Assets;
#if WINDOWS_GUI
using BethesdaMultitool.CLI.Rendering.World;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;
using BethesdaMultitool.Core.Formats.SpeedTree;
using BethesdaMultitool.Core.WorldData;
#endif

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>Captures a bounded native terrain/material view under explicit neutral lighting.</summary>
internal static class WorldTerrainNativeCaptureCommand
{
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
        command.Arguments.Add(input);
        foreach (var option in new Option[] { output, world, x, y, cells, size, water, imageSpace, textures, loadOrder, allowMissing })
        {
            command.Options.Add(option);
        }
        if (includeReferences) { command.Options.Add(meshes); }
        command.SetAction((parsed, token) =>
        {
            try
            {
                token.ThrowIfCancellationRequested();
                ArgumentException.ThrowIfNullOrWhiteSpace(parsed.GetValue(imageSpace));
                ValidateOptions(parsed.GetValue(world)!, parsed.GetValue(x), parsed.GetValue(y), parsed.GetValue(cells),
                    parsed.GetValue(size), parsed.GetValue(output)!, parsed.GetValue(loadOrder), parsed.GetValue(allowMissing));
#if WINDOWS_GUI
                return RunAsync(parsed.GetValue(input)!, parsed.GetValue(output)!, parsed.GetValue(world)!,
                    parsed.GetValue(x), parsed.GetValue(y), parsed.GetValue(cells), parsed.GetValue(size),
                    parsed.GetValue(textures), parsed.GetValue(loadOrder), parsed.GetValue(allowMissing),
                    parsed.GetValue(imageSpace)!, token, includeReferences,
                    includeReferences ? parsed.GetValue(meshes) : null, parsed.GetValue(water));
#else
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
    /// <exception cref="ArgumentException">The request cannot be admitted without changing its stated bounds or source policy.</exception>
    internal static void ValidateOptions(string selector, int x, int y, int cells, int imageSize, string output,
        string[]? loadOrder = null, bool allowMissing = false)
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
    /// <returns>Zero for a published PNG, one for failure, two for unsupported input and 130 for cancellation.</returns>
    private static async Task<int> RunAsync(string input, string output, string selector, int x, int y, int cells,
        int imageSize, string[]? textureArchives, string[]? loadOrder, bool allowMissing,
        string imageSpaceSelector, CancellationToken token, bool includeReferences, string[]? meshArchives, bool includeWater)
    {
        UnifiedAnalysisResult? loaded = null;
        try
        {
            token.ThrowIfCancellationRequested();
            WorldPreviewCommand.ValidateDestination(output);
            var selected = await SelectedViewCli.LoadAsync(input,
                includeReferences && loadOrder is not { Length: > 0 } ? [Path.GetFullPath(input)] : loadOrder,
                allowMissing, token);
            if (selected is null)
            {
                loaded = await CliSemanticLoader.TryLoadAsync(input, CliText.Get("Cli_WorldTerrain_Loading"),
                    new SemanticFileLoadOptions { FileType = AnalysisFileType.EsmFile }, token);
            }
            token.ThrowIfCancellationRequested();
            var records = selected?.Records ?? loaded?.Records;
            if (records is null) { return 1; }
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
            var imageSpaceContext = new WorldTerrainImageSpaceContext(records.Game, world, records.Worldspaces,
                records.ImageSpaces, imageSpaceSelector)
            { Climates = records.Climate, Weathers = records.Weather, Modifiers = records.ImageSpaceModifiers };
            var waterContext = includeWater ? new WorldWaterCaptureContext(records.Game, world, records.Worldspaces,
                records.Water.ToDictionary(record => record.FormId), region, x, y, cells, token) : null;
            WorldReferenceCaptureContext? references = null;
            if (includeReferences)
            {
                var actors = new WorldActorCatalog(NpcAppearanceResolver.Build(selected!.Order, selected.Index, token), selected, token);
                var meshPlan = meshArchives is { Length: > 0 }
                    ? ResolveTexturePlan(input, sources, meshArchives, token)
                    : AssetSourceDiscovery.Discover(input, sources, includeLooseFiles: true, cancellationToken: token).MeshPlan!;
                references = new(WorldMapOverlayBuilder.BuildCaptureCache(records, world, actors), input, meshPlan,
                    texturePlan, SpeedTreeRecordSource.BuildLeafTextureMap(records), SpeedTreeRecordSource.BuildDimmingMap(records))
                { Cells = WorldReferenceCaptureCells.Select(world, x, y, cells, token) };
            }
            // Capture owns this source even when initialization or retirement fails. Never dispose it twice.
            var transferredSource = loaded;
            loaded = null;
            var captured = WorldTerrainNativeCapture12.Capture(region, records.Game, landTextures, textureSets,
                texturePlan, imageSize, x, y, cells, imageSpaceContext, transferredSource, token, references, waterContext);
            token.ThrowIfCancellationRequested();
            await WorldPreviewCommand.SaveRgbaAsync(captured.Image.Pixels, captured.Image.Width, captured.Image.Height,
                output, token);
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_World", world.FormId.ToString("X8"), world.EditorId ?? world.FullName, records.Game));
            foreach (var source in sources) { Console.WriteLine(CliText.Format("Cli_WorldTerrain_Source", source)); }
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_Region", x, (long)x + cells - 1, y, (long)y + cells - 1, imageSize));
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_Result", captured.TerrainCells, captured.TerrainQuadrants,
                captured.TextureCount, captured.IsSoftwareAdapter ? "WARP" : "hardware"));
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_ImageSpaceResult", captured.ImageSpace.Source,
                captured.ImageSpace.FormId?.ToString("X8") ?? "-", captured.ImageSpace.EditorId ?? "-",
                captured.ImageSpace.FocusCellFormId?.ToString("X8") ?? "-", captured.ImageSpace.Settings.Mode,
                captured.ImageSpace.UsesBuiltInDefault));
            Console.WriteLine(CliText.Format("Cli_WorldTerrain_WeatherGradeResult", captured.ImageSpace.WeatherSource,
                captured.ImageSpace.ClimateWorldFormId?.ToString("X8") ?? "-",
                captured.ImageSpace.ClimateFormId?.ToString("X8") ?? "-",
                captured.ImageSpace.WeatherFormId?.ToString("X8") ?? "-",
                captured.ImageSpace.WeatherEvaluation?.Telemetry ?? "-"));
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
            Console.WriteLine(CliText.Get(includeWater ? "Cli_WorldTerrain_WaterScope" :
                includeReferences ? "Cli_WorldNative_Scope" : "Cli_WorldTerrain_Scope"));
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
#endif
}
