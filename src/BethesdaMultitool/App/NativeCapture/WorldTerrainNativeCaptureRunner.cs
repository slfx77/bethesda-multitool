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
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Formats.SpeedTree;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.WorldData.TerrainClipmap;
using static BethesdaMultitool.CLI.Commands.Render.WorldTerrainNativeCaptureCommand;

namespace BethesdaMultitool.CLI.Commands.Render;

/// <summary>
///     The native branch of <c>render world-terrain</c> and <c>render world</c> (CORE-SPLIT): the text that was
///     <see cref="WorldTerrainNativeCaptureCommand" />'s <c>#if WINDOWS_GUI</c> RunAsync and RunGridsAsync, moved
///     whole into the Windows executable, which reaches it through <c>IWindowsNativeCapture</c>.
/// </summary>
internal static class WorldTerrainNativeCaptureRunner
{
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
    internal static async Task<int> RunAsync(string input, string output, string selector, int x, int y,
        int cells, int imageSize, string[]? textureArchives, string[]? loadOrder, bool allowMissing,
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
                UsesSkyrimSeStockDisplay = records.Game == BethesdaGame.Skyrim
                    && SkyrimDisplaySource.UsesSpecialEdition(input, sources),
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
                UsesSkyrimSeStockDisplay = records.Game == BethesdaGame.Skyrim
                    && SkyrimDisplaySource.UsesSpecialEdition(input, sources),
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
}
