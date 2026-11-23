using BethesdaMultitool;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.FileFormat;
using BethesdaMultitool.Core.Formats.Esm.Parsing.Handlers;
using BethesdaMultitool.Core.Formats.Esm.Plugin.AssetPacking;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.WorldData;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.Semantic.LoadOrder;
using BethesdaMultitool.Core.Formats.Nif.Rendering.NpcAssembly;

namespace BethesdaRendererProfiler;

internal static class RendererProfilerDataLoader
{
    internal static async Task<WorldViewData> LoadAsync(
        RendererProfilerOptions options,
        IProgress<string>? progress = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(options.InputPath))
        {
            return await LoadDataDirectoryAsync(options, progress, cancellationToken);
        }

        var loadOrderPaths = await CollectLoadOrderPathsAsync(options, progress, cancellationToken);
        progress?.Report($"Loading primary source {Path.GetFileName(options.InputPath)}...");
        var primary = await LoadSourceAsync(options.InputPath, progress, cancellationToken);
        var actorSources = new List<SemanticSource> { primary };

        var semantic = primary.Records;
        if (loadOrderPaths.Count > 0)
        {
            progress?.Report($"Loading {loadOrderPaths.Count} load-order source(s)...");
            var loadOrder = await LoadSourceSetAsync(loadOrderPaths, progress, cancellationToken);
            actorSources.AddRange(loadOrder.Sources);
            // Full path, not just the name: the mapper reads this file's MAST list to place its
            // masters on the slots its own raw FormIDs already name (Tes4LoadOrderFormIdMapper).
            // A DMP primary passes null instead and keeps raw runtime FormIDs.
            var loadOrderRecords = loadOrder.BuildMergedRecords(
                primary.FileType == AnalysisFileType.EsmFile
                    ? primary.FilePath
                    : null);
            if (loadOrderRecords is not null)
            {
                semantic = loadOrderRecords.MergeWith(semantic);

                // Mirror the GUI's default-ON "Master ESM terrain" preview for dump primaries
                // (SingleFileTab.PopulateWorldMapAsync): grid-keyed per-category LAND fill plus
                // the heightmap hole-fill from the Load Order masters. Without it, a headless
                // capture of a dump diverges from what the app shows — and the capture MUST equal
                // the live renderer.
                if (primary.FileType == AnalysisFileType.Minidump)
                {
                    var enriched = EsmLandEnricher
                        .EnrichCellsWithMasterEsmLandFallback(semantic.Cells, loadOrderRecords.Cells);
                    for (var i = 0; i < semantic.Cells.Count; i++)
                    {
                        semantic.Cells[i] = enriched[i];
                    }
                }

                // Same post-merge pass the GUI runs (SingleFileTab.WorldMap.cs): re-link cells
                // against the merged list, then resolve placed-object meshes against the merged
                // base set. Parse-time enrichment is per-source, so a ref placing a base defined
                // in another file is born with ModelPath == null and the renderer silently drops
                // it (RenderableReference.TryBuild) — a converted plugin's refs onto master bases
                // rendered as "missing entirely" until this ran.
                semantic.RelinkWorldspaceCells().ResolvePlacedModels();

                // The land-rule pass the GUI runs after its merge (SingleFileTab.WorldMap.cs): each plugin was parsed
                // alone, so a cell holds its overriding plugin's PNAM bit 0 terrain and hidden-quadrant mask.
                CellLinkageHandler.ApplyParentLandRulesToMergedRecords(semantic,
                    primary.FileType == AnalysisFileType.Minidump ? loadOrderRecords : null,
                    preserveEffectiveTerrain: primary.FileType == AnalysisFileType.Minidump);
            }
        }

        progress?.Report("Building world-view render data...");
        var data = TryBuildSelectedWorld(actorSources, primary.FilePath, cancellationToken)
            ?? WorldMapOverlayBuilder.BuildFromRecords(semantic, primary.FilePath);
        data.AdditionalDataPaths = loadOrderPaths;
        data.AssetDataDirectories = options.AssetDataDirectories;
        // WorldMapOverlayBuilder does not set this — the GUI session does, and until now the
        // profiler did not, so every headless run silently rendered a dump with the renamed-asset
        // fuzzy fallback and loose-file overrides DISABLED (WorldView3DControl.Pipeline.cs gates
        // both on it). Prototype dumps reference mesh paths that were renamed before the shipped
        // archives, so exact-only resolution drops precisely the assets a dump most needs.
        data.IsMemoryDump = primary.FileType == AnalysisFileType.Minidump;
        if (data.IsMemoryDump)
        {
            var sidecar = MeshRenameMapService.SidecarPathFor(primary.FilePath);
            if (options.ResolveRenames)
            {
                progress?.Report("Resolving renamed mesh paths against donor Data folders...");
                var donorDataDirs = options.AssetDataDirectories.Select(ResolveDataDir).ToList();
                var built = MeshRenameMapService.Build(
                    data.ModelPathIndex.Values, donorDataDirs, cancellationToken);
                MeshRenameMapService.Save(sidecar, built.Renames, donorDataDirs);
                progress?.Report(
                    $"Rename pass: {built.Considered} mesh paths, {built.Renamed} renamed, " +
                    $"{built.Exact} exact, {built.Missing} missing, " +
                    $"{built.CrossRootDeclined} cross-root declined -> {Path.GetFileName(sidecar)}");
                data.MeshPathRenames = built.Renames;
            }
            else
            {
                data.MeshPathRenames = MeshRenameMapService.TryLoad(sidecar);
                if (data.MeshPathRenames is { Count: > 0 } loaded)
                {
                    progress?.Report(
                        $"Loaded {loaded.Count} persisted mesh rename(s) from {Path.GetFileName(sidecar)}.");
                }
            }
        }

        return data;
    }

    /// <summary>
    ///     Donor directories are configured as build roots or Data folders interchangeably;
    ///     DataFolderIndex wants the Data folder itself, so descend when the root has one.
    /// </summary>
    private static string ResolveDataDir(string dir)
    {
        var dataDir = Path.Combine(dir, "Data");
        return Directory.Exists(dataDir) && !Directory.EnumerateFiles(dir, "*.bsa").Any()
            ? dataDir
            : dir;
    }

    private static async Task<WorldViewData> LoadDataDirectoryAsync(
        RendererProfilerOptions options,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        progress?.Report($"Resolving load order from {options.DataDirectory}...");
        var sourcePaths = await SemanticSourceSetBuilder.GetOrderedBaseDirectoryFilesAsync(
            options.DataDirectory!,
            cancellationToken);
        if (sourcePaths.Count == 0)
        {
            throw new InvalidOperationException($"No ESM/ESP sources found in {options.DataDirectory}.");
        }

        progress?.Report($"Loading {sourcePaths.Count} source(s) from Data directory...");
        var sourceSet = await LoadSourceSetAsync(sourcePaths, progress, cancellationToken);
        var records = sourceSet.BuildMergedRecords();
        if (records is null)
        {
            throw new InvalidOperationException("The resolved Data directory produced no parsed records.");
        }

        // Each plugin was parsed alone: apply the land rules again over the merged records, as the GUI does.
        if (sourceSet.Sources.Count > 1)
        {
            CellLinkageHandler.ApplyParentLandRulesToMergedRecords(records);
        }

        progress?.Report("Building world-view render data...");
        var sourcePath = sourceSet.GetTerrainFilePath() ?? sourcePaths[^1];
        var data = TryBuildSelectedWorld(sourceSet.Sources, sourcePath, cancellationToken)
            ?? WorldMapOverlayBuilder.BuildFromRecords(records, sourcePath);
        data.AdditionalDataPaths = sourceSet.Sources.Select(source => source.FilePath).ToArray();
        data.AssetDataDirectories = options.AssetDataDirectories;
        return data;
    }

    private static WorldViewData? TryBuildSelectedWorld(IEnumerable<SemanticSource> sources,
        string primaryPath, CancellationToken cancellationToken)
    {
        var materialized = sources.ToArray();
        if (materialized is [var single] && single.FileType == AnalysisFileType.EsmFile &&
            single.RawResult?.EsmRecords is { Game: BethesdaGame.Fallout4 or BethesdaGame.Fallout76 } scan)
        {
            var standalone = WorldMapOverlayBuilder.BuildFromRecords(single.Records, primaryPath);
            standalone.ActorCatalog = StandaloneFalloutWorldActors.TryCreate(single.FilePath, scan, cancellationToken);
            return standalone;
        }
        if (materialized.Any(source => source.FileType != AnalysisFileType.EsmFile ||
            source.RawResult?.EsmRecords?.Game is not (BethesdaGame.Fallout3 or BethesdaGame.FalloutNewVegas)))
            return null;
        if (materialized.Select(source => source.Records.Game).Distinct().Count() != 1)
            throw new InvalidOperationException("A world actor preview requires plugins from the same game.");
        var order = PrimaryPluginOrder.Create(primaryPath,
            materialized.Where(source => source.FilePath != primaryPath).Select(source => source.FilePath).ToArray(),
            PluginLoadOrder.ReadMasters);
        var byPath = materialized.ToDictionary(source => Path.GetFullPath(source.FilePath), StringComparer.OrdinalIgnoreCase);
        var selected = LoadOrderSelectionView.FromParsedSources(order, order.Entries.Select(entry =>
        {
            var source = byPath[entry.Path];
            return (entry, source.Records, source.RawResult!.EsmRecords!);
        }).ToArray());
        var data = WorldMapOverlayBuilder.BuildFromRecords(selected.Records, primaryPath);
        data.ActorCatalog = new WorldActorCatalog(NpcAppearanceResolver.Build(order, selected.Index, cancellationToken));
        return data;
    }

    private static async Task<List<string>> CollectLoadOrderPathsAsync(
        RendererProfilerOptions options,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var paths = new List<string>(options.LoadOrderPaths);
        if (!string.IsNullOrWhiteSpace(options.DataDirectory))
        {
            progress?.Report($"Resolving load order from {options.DataDirectory}...");
            var resolved = await SemanticSourceSetBuilder.GetOrderedBaseDirectoryFilesAsync(
                options.DataDirectory,
                cancellationToken);
            paths.AddRange(resolved);
        }

        return paths
            .Where(path => !string.Equals(path, options.InputPath, StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static async Task<SemanticSource> LoadSourceAsync(
        string path,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        var request = new SemanticSourceRequest
        {
            FilePath = path,
            FileType = FileTypeDetector.Detect(path)
        };

        var source = await SemanticSourceSetBuilder.LoadSourceAsync(
            request,
            new Progress<AnalysisProgress>(p =>
                progress?.Report($"{Path.GetFileName(path)}: {p.Phase}...")),
            new Progress<(int percent, string phase)>(p =>
                progress?.Report($"{Path.GetFileName(path)}: {p.phase} ({p.percent}%)")),
            cancellationToken);

        progress?.Report($"Loaded {Path.GetFileName(path)} ({source.Records.TotalRecordsParsed:N0} records).");
        return source;
    }

    private static async Task<SemanticSourceSet> LoadSourceSetAsync(
        IReadOnlyList<string> paths,
        IProgress<string>? progress,
        CancellationToken cancellationToken)
    {
        return await SemanticSourceSetBuilder.LoadSourcesAsync(
            paths.Select(path => new SemanticSourceRequest
            {
                FilePath = path,
                FileType = FileTypeDetector.Detect(path)
            }),
            (index, total, request) => new Progress<AnalysisProgress>(p =>
                progress?.Report(
                    $"{Path.GetFileName(request.FilePath)} ({index + 1}/{total}): {p.Phase}...")),
            (index, total, request) => new Progress<(int percent, string phase)>(p =>
                progress?.Report(
                    $"{Path.GetFileName(request.FilePath)} ({index + 1}/{total}): {p.phase} ({p.percent}%)")),
            cancellationToken);
    }
}
