using System.IO.MemoryMappedFiles;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Carving;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Extraction;
using BethesdaMultitool.Core.Formats.Esm.Export.Geck;
using BethesdaMultitool.Core.Formats.Esm.Export.Heightmap;
using BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;
using BethesdaMultitool.Core.Formats.Esm.Export.Report;
using BethesdaMultitool.Core.Formats.Esm.Export.Scripts;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.Records.Quest;
using BethesdaMultitool.Core.Formats.Esm.Parsing;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Games;
using BethesdaMultitool.Core.RuntimeBuffer;
using BethesdaMultitool.Core.Utils;

namespace BethesdaMultitool.Core.Minidump;

/// <summary>
///     Generates ESM semantic reports, heightmaps, runtime asset exports, and
///     post-carve sound name enrichment during minidump extraction.
/// </summary>
internal static class MinidumpExtractionReporter
{
    /// <summary>
    ///     Generate ESM semantic report, heightmap images, and runtime asset exports.
    ///     Returns the RecordCollection for post-processing (e.g., sound/mesh name enrichment).
    /// </summary>
    internal static async Task<(bool reportGenerated, int heightmapsExported, int scriptsExtracted,
            int runtimeTexturesExported, int runtimeMeshesExported, RecordCollection? records)>
        GenerateEsmOutputsAsync(
            AnalysisResult analysisResult,
            string filePath,
            string extractDir,
            IProgress<ExtractionProgress>? progress,
            RecordCollection? supplementaryRecords = null)
    {
        var reportGenerated = false;
        var heightmapsExported = 0;
        var scriptsExtracted = 0;
        var runtimeTexturesExported = 0;
        var runtimeMeshesExported = 0;

        if (analysisResult.EsmRecords == null)
        {
            return (reportGenerated, heightmapsExported, scriptsExtracted,
                runtimeTexturesExported, runtimeMeshesExported, null);
        }

        progress?.Report(new ExtractionProgress
        {
            PercentComplete = 92,
            CurrentOperation = "Generating ESM semantic report..."
        });

        try
        {
            // Open memory-mapped file for accessor-based reconstruction
            var fileInfo = new FileInfo(filePath);
            using var mmf =
                MemoryMappedFile.CreateFromFile(filePath, FileMode.Open, null, 0, MemoryMappedFileAccess.Read);
            using var accessor = mmf.CreateViewAccessor(0, fileInfo.Length, MemoryMappedFileAccess.Read);

            // Generate semantic parse with accessor for full data access
            // Pass MinidumpInfo to enable runtime C++ struct reading for types with poor ESM coverage
            var parser = new RecordParser(
                analysisResult.EsmRecords,
                analysisResult.FormIdMap,
                accessor,
                fileInfo.Length,
                analysisResult.MinidumpInfo);
            var semanticResult = parser.ParseAll();
            var authority = CellWorldspaceAuthorityJson.Load(null);
            CellWorldspaceAuthorityApplier.Apply(
                semanticResult,
                authority.CellToWorldspace,
                authority.WorldspaceNames,
                analysisResult.EsmRecords,
                authority.Cells,
                authority.RefToCell,
                authority.RefWindows);
            var stringData = RuntimeStringReportHelper.Extract(analysisResult, accessor);

            // Merge supplementary records (load order) for name enrichment. The dump's own scripts and
            // game are taken first: the per-script export labels every file with the dump's provenance,
            // so a load-order script merged in here must never reach it.
            var dumpGame = semanticResult.Game;
            (semanticResult, var dumpScripts) = SelectDumpScripts(semanticResult, supplementaryRecords);

            var worldspaceNames = WorldspaceNameIndex.Build(semanticResult, analysisResult.FormIdMap);

            // Generate all GECK-style reports (split CSVs + assets + runtime EditorIDs)
            var sources = new ReportDataSources(
                semanticResult, analysisResult.FormIdMap,
                analysisResult.EsmRecords.AssetStrings,
                analysisResult.EsmRecords.RuntimeEditorIds,
                stringData?.StringPool,
                stringData?.OwnershipAnalysis,
                IsMemoryDump: true);
            var allReports = GeckReportGenerator.GenerateAllReports(sources);
            var esmDir = Path.Combine(extractDir, "esm_data");
            Directory.CreateDirectory(esmDir);

            // Write all report files
            foreach (var (filename, content) in allReports)
            {
                var reportPath = Path.Combine(esmDir, filename);
                await File.WriteAllTextAsync(reportPath, content);
            }

            // Export the dump's own scripts as individual files (verbatim source, decompiled
            // reconstructions for the rest, and a manifest) — never the load-order fallbacks.
            if (dumpScripts.Count > 0)
            {
                scriptsExtracted = await ExportDumpScriptsAsync(
                    dumpScripts, analysisResult, filePath, esmDir, dumpGame);
            }

            reportGenerated = allReports.Count > 0;

            progress?.Report(new ExtractionProgress
            {
                PercentComplete = 95,
                CurrentOperation = "Exporting heightmap images..."
            });

            // Export heightmaps as PNG images (grayscale - individual cells lack context for color gradients)
            var hasStandaloneHeightmaps = analysisResult.EsmRecords.Heightmaps.Count > 0;
            var hasLandHeightmaps = analysisResult.EsmRecords.LandRecords.Any(l => l.Heightmap != null);
            var hasLandVisuals = analysisResult.EsmRecords.LandRecords.Any(l =>
                l.VisualData?.HasAny == true || l.RuntimeTerrainMesh?.HasColors == true);
            if (hasStandaloneHeightmaps || hasLandHeightmaps || hasLandVisuals)
            {
                var heightmapsDir = Path.Combine(esmDir, "heightmaps");
                var standaloneHeightmaps = analysisResult.EsmRecords.Heightmaps;
                var heightmapExportService = new HeightmapExportService();
                if (hasStandaloneHeightmaps)
                {
                    var standaloneMatches = StandaloneHeightmapResolver.Resolve(
                        analysisResult.EsmRecords.Heightmaps,
                        analysisResult.EsmRecords.LandRecords);
                    StandaloneHeightmapResolver.WriteCsv(
                        Path.Combine(heightmapsDir, "standalone_heightmap_diagnostics.csv"),
                        standaloneMatches,
                        worldspaceNames);
                    standaloneHeightmaps = standaloneMatches
                        .Where(row => row.Status != StandaloneHeightmapStatus.ExactLandMatch)
                        .Select(row => row.Heightmap)
                        .ToList();

                    await heightmapExportService.ExportStandaloneHeightmapsAsync(
                        standaloneHeightmaps,
                        analysisResult.EsmRecords.CellGrids,
                        heightmapsDir,
                        false);
                }

                if (hasLandHeightmaps)
                {
                    await heightmapExportService.ExportLandRecordsAsync(
                        analysisResult.EsmRecords.LandRecords,
                        heightmapsDir,
                        false,
                        worldspaceNames);
                }

                if (hasLandVisuals)
                {
                    await heightmapExportService.ExportLandVisualsAsync(
                        analysisResult.EsmRecords.LandRecords,
                        heightmapsDir,
                        worldspaceNames);
                }

                heightmapsExported = standaloneHeightmaps.Count +
                                     analysisResult.EsmRecords.LandRecords.Count(l => l.Heightmap != null);

                // Also try to generate composite worldmap (grayscale for consistency)
                // Use LAND records as primary positioning source when available
                if (analysisResult.EsmRecords.CellGrids.Count > 0 ||
                    analysisResult.EsmRecords.LandRecords.Count > 0)
                {
                    await heightmapExportService.ExportWorldspaceCompositeWorldmapsAsync(
                        standaloneHeightmaps,
                        analysisResult.EsmRecords.CellGrids,
                        analysisResult.EsmRecords.LandRecords,
                        heightmapsDir,
                        false,
                        worldspaceNames);
                }
            }

            // Export runtime in-memory textures as DDS
            if (analysisResult.RuntimeTextures is { Count: > 0 })
            {
                progress?.Report(new ExtractionProgress
                {
                    PercentComplete = 96,
                    CurrentOperation = $"Exporting {analysisResult.RuntimeTextures.Count} runtime textures..."
                });

                var texturesDir = Path.Combine(extractDir, "textures");
                DdsExporter.ExportAll(analysisResult.RuntimeTextures, texturesDir);
                runtimeTexturesExported = analysisResult.RuntimeTextures.Count;
            }

            // Export runtime in-memory 3D meshes as OBJ (filter out UI/HUD meshes)
            if (analysisResult.RuntimeMeshes is { Count: > 0 })
            {
                var meshes3D = analysisResult.RuntimeMeshes.Where(m => m.Is3D).ToList();
                if (meshes3D.Count > 0)
                {
                    progress?.Report(new ExtractionProgress
                    {
                        PercentComplete = 97,
                        CurrentOperation = $"Exporting {meshes3D.Count} 3D meshes..."
                    });

                    var modelNameIndex = AssetNameResolver.BuildModelNameIndex(semanticResult);
                    var sceneGraph = analysisResult.SceneGraphMap
                                     ?? new Dictionary<long, SceneGraphInfo>();

                    var glbDir = Path.Combine(extractDir, "glb");

                    MeshGlbExporter.ExportMultiple(meshes3D,
                        Path.Combine(glbDir, "meshes_3d_combined.glb"),
                        sceneGraph, modelNameIndex);

                    var meshDir = Path.Combine(glbDir, "3d");
                    Directory.CreateDirectory(meshDir);
                    for (var i = 0; i < meshes3D.Count; i++)
                    {
                        var mesh = meshes3D[i];
                        var name = AssetNameResolver.ResolveMeshName(
                            mesh, i, sceneGraph, modelNameIndex);
                        MeshGlbExporter.Export(mesh, Path.Combine(meshDir, $"{name}.glb"), name);
                    }

                    MeshGlbExporter.ExportSummary(meshes3D,
                        Path.Combine(glbDir, "meshes_summary.csv"));

                    runtimeMeshesExported = meshes3D.Count;
                }
            }

            progress?.Report(new ExtractionProgress
            {
                PercentComplete = 98,
                CurrentOperation = $"ESM report generated, {heightmapsExported} heightmaps exported"
            });

            return (reportGenerated, heightmapsExported, scriptsExtracted,
                runtimeTexturesExported, runtimeMeshesExported, semanticResult);
        }
        catch (Exception ex)
        {
            // Log but don't fail extraction if ESM report generation fails
            Console.WriteLine($"[ESM] Report generation failed: {ex.Message}");
        }

        return (reportGenerated, heightmapsExported, scriptsExtracted,
            runtimeTexturesExported, runtimeMeshesExported, null);
    }

    /// <summary>
    ///     Merges the load-order <paramref name="supplementaryRecords" /> under the dump's records (for name
    ///     enrichment) and returns, separately, the scripts the DUMP itself holds, captured before the merge.
    ///     <see cref="RecordCollection.MergeWith" /> keeps every base record whose FormID the dump lacks, so
    ///     after it the script list mixes load-order scripts with dump scripts; exporting that list under the
    ///     dump's provenance would present retail-fallback scripts as captured content.
    /// </summary>
    /// <param name="dumpRecords">The dump's semantic parse.</param>
    /// <param name="supplementaryRecords">Load-order records, or null when none were supplied.</param>
    /// <returns>The records for reports (merged when supplementary records exist) and the dump's own scripts.</returns>
    internal static (RecordCollection Records, IReadOnlyList<ScriptRecord> DumpScripts) SelectDumpScripts(
        RecordCollection dumpRecords,
        RecordCollection? supplementaryRecords)
    {
        ArgumentNullException.ThrowIfNull(dumpRecords);
        IReadOnlyList<ScriptRecord> dumpScripts = [.. dumpRecords.Scripts];
        var records = supplementaryRecords is null ? dumpRecords : supplementaryRecords.MergeWith(dumpRecords);
        return (records, dumpScripts);
    }

    /// <summary>
    ///     Writes the dump's scripts to <c>esm_data/scripts/</c> under a memory-dump source description (the
    ///     dump is hashed once, as a stream). A failure here is logged and does not stop the remaining
    ///     extraction outputs.
    /// </summary>
    /// <returns>The number of scripts exported, or 0 when the export failed.</returns>
    private static async Task<int> ExportDumpScriptsAsync(
        IReadOnlyList<ScriptRecord> dumpScripts,
        AnalysisResult analysisResult,
        string filePath,
        string esmDir,
        BethesdaGame dumpGame)
    {
        try
        {
            var source = ScriptExportSource.Describe(filePath, analysisResult, dumpGame, true, null);
            var summary = await EsmRecordExporter.ExportParsedScriptsAsync(
                dumpScripts, analysisResult.FormIdMap, esmDir, source);
            return summary?.ScriptCount ?? 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Logger.Instance.Warn($"[ESM] Script export failed: {ex.Message}");
            return 0;
        }
    }

    /// <summary>
    ///     Post-carve enrichment: rename carved XMA/audio files using SOUN record EditorIDs.
    ///     Correlates CarveEntry.OriginalPath (embedded game path) with SoundRecord.FileName
    ///     to discover the semantic EditorID, then renames the output file on disk.
    /// </summary>
    internal static async Task EnrichCarvedSoundNames(
        List<CarveEntry> entries,
        string extractDir,
        RecordCollection semanticResult)
    {
        var soundIndex = AssetNameResolver.BuildSoundNameIndex(semanticResult.Sounds);
        if (soundIndex.Count == 0)
        {
            return;
        }

        var renamed = 0;
        foreach (var entry in entries)
        {
            if (!entry.FileType.StartsWith("xma", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (string.IsNullOrEmpty(entry.OriginalPath))
            {
                continue;
            }

            var normalizedPath = entry.OriginalPath.Replace('\\', '/').TrimStart('/');
            if (!soundIndex.TryGetValue(normalizedPath, out var editorId))
            {
                continue;
            }

            // Find the actual file on disk (may be in xma/ or audio/ folder after conversion)
            var currentPath = Path.Combine(extractDir, entry.FileType, entry.Filename);
            if (!File.Exists(currentPath))
            {
                // Try the audio/ folder for converted WAV files
                var audioDir = Path.Combine(extractDir, "audio");
                if (Directory.Exists(audioDir))
                {
                    var wavName = Path.ChangeExtension(entry.Filename, ".wav");
                    var wavPath = Path.Combine(audioDir, wavName);
                    if (File.Exists(wavPath))
                    {
                        currentPath = wavPath;
                    }
                    else
                    {
                        continue;
                    }
                }
                else
                {
                    continue;
                }
            }

            var ext = Path.GetExtension(currentPath);
            var dir = Path.GetDirectoryName(currentPath)!;
            var newName = BinaryUtils.SanitizeFilename(AssetNameResolver.SanitizeFileName(editorId)) + ext;
            var newPath = Path.Combine(dir, newName);

            // Handle collisions
            var counter = 1;
            while (File.Exists(newPath) && !string.Equals(newPath, currentPath, StringComparison.OrdinalIgnoreCase))
            {
                newPath = Path.Combine(dir,
                    $"{BinaryUtils.SanitizeFilename(AssetNameResolver.SanitizeFileName(editorId))}_{counter++}{ext}");
            }

            if (!string.Equals(newPath, currentPath, StringComparison.OrdinalIgnoreCase) && File.Exists(currentPath))
            {
                try
                {
                    File.Move(currentPath, newPath);
                    entry.Filename = Path.GetFileName(newPath);
                    renamed++;
                }
                catch (IOException)
                {
                    // Skip files that can't be renamed (locked, etc.)
                }
            }
        }

        // Re-save manifest with updated filenames
        if (renamed > 0)
        {
            await CarveManifest.SaveAsync(extractDir, entries);
        }
    }
}
