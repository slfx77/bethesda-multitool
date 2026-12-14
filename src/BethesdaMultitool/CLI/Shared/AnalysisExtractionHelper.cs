using System.Globalization;
using System.IO.MemoryMappedFiles;
using System.Text;
using BethesdaMultitool.Core.Analysis;
using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Export.Geck;
using BethesdaMultitool.Core.Formats.Esm.Export.Heightmap;
using BethesdaMultitool.Core.Formats.Esm.Export.ModelExport;
using BethesdaMultitool.Core.Formats.Esm.Export.Report;
using BethesdaMultitool.Core.Formats.Esm.Export.Scripts;
using BethesdaMultitool.Core.Formats.Esm.Export.Support;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Records;
using BethesdaMultitool.Core.Formats.Esm.Runtime;
using BethesdaMultitool.Core.RuntimeBuffer;
using BethesdaMultitool.Core.Semantic;
using BethesdaMultitool.Core.Strings;
using Spectre.Console;
using static BethesdaMultitool.Core.Diagnostics.LogLevel;

namespace BethesdaMultitool.CLI.Shared;

/// <summary>
///     Helper for extracting and exporting data from memory dump analysis results.
///     Handles ESM record export, heightmap PNGs, runtime meshes, textures, and string pools.
/// </summary>
internal static class AnalysisExtractionHelper
{
    internal static async Task ExtractEsmRecordsAsync(string input, string extractEsm,
        AnalysisResult result, bool verbose, AnalysisStages? stages = null)
    {
        stages ??= new AnalysisStages();
        stages.CancellationToken.ThrowIfCancellationRequested();
        // Set logger level based on verbose flag
        if (verbose)
        {
            Logger.Instance.Level = Debug;
        }

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine($"[blue]Exporting ESM records to:[/] {extractEsm}");
        Directory.CreateDirectory(extractEsm);

        // Run full semantic parse with memory-mapped file access
        // This enables runtime C++ struct reading for types with poor ESM coverage
        RecordCollection semanticResult;
        RuntimeStringOwnershipAnalysis? stringOwnership;
        StringPoolSummary? stringPool;
        using (var loaded = stages.Run("semantic parse", _ => SemanticFileLoader.LoadFromAnalysisResult(
                   input,
                   result,
                   SemanticFileLoader.ResolveSemanticFileType(input), cancellationToken: stages.CancellationToken)))
        {
            semanticResult = loaded.Records;

            // Show BSStringT read diagnostics for DMP files
            if (result.MinidumpInfo != null)
            {
                var bsReport = BSStringDiagnostics.GetReport(true);
                if (!bsReport.StartsWith("No BSStringT", StringComparison.Ordinal))
                {
                    AnsiConsole.MarkupLine("\n[bold]BSStringT Read Diagnostics:[/]");
                    AnsiConsole.WriteLine(bsReport);
                }
            }

            // Extract string pool data to enrich the CSV exports
            var stringData = ExtractRuntimeStringData(result, loaded.Accessor!, stages);
            stringPool = stringData?.StringPool;
            stringOwnership = stringData?.OwnershipAnalysis;
        }

        // Generate all reports (split CSVs + assets + runtime EditorIDs + string pool)
        var sources = new ReportDataSources(
            semanticResult, result.FormIdMap,
            result.EsmRecords!.AssetStrings,
            result.EsmRecords.RuntimeEditorIds,
            stringPool,
            stringOwnership,
            IsMemoryDump: true);
        var splitReports = stages.Run("report generation", _ => GeckReportGenerator.GenerateAllReports(sources));
        foreach (var (filename, content) in splitReports)
        {
            await File.WriteAllTextAsync(Path.Combine(extractEsm, filename), content, stages.CancellationToken);
        }

        if (stringPool != null)
        {
            AnsiConsole.MarkupLine(
                $"  String pool: {stringPool.DialogueLines:N0} dialogue, " +
                $"{stringPool.FilePaths:N0} paths, {stringPool.EditorIds:N0} EditorIDs");
        }

        // Export captured script fragments as .gek files with the input identity and hash.
        await EsmRecordExporter.ExportScriptSourcesAsync(result.EsmRecords.ScriptSources, extractEsm, result.FilePath);
        await stages.RunAsync("script export", async _ =>
        {
            var source = ScriptExportSource.Describe(input, result, semanticResult.Game,
                result.MinidumpInfo is not null, null);
            await EsmRecordExporter.ExportParsedScriptsAsync(
                semanticResult.Scripts, result.FormIdMap, extractEsm, source);
        });

        AnsiConsole.MarkupLine($"[green]ESM export complete.[/] {splitReports.Count} CSV files generated");
        AnsiConsole.MarkupLine($"  NPCs: {semanticResult.Npcs.Count}, Weapons: {semanticResult.Weapons.Count}, " +
                               $"Quests: {semanticResult.Quests.Count}, Dialogue: {semanticResult.Dialogues.Count}, " +
                               $"Cells: {semanticResult.Cells.Count}");

        var worldspaceNames = WorldspaceNameIndex.Build(semanticResult, result.FormIdMap);
        await ExportHeightmapPngsAsync(result.EsmRecords!, extractEsm, worldspaceNames);
    }

    internal static async Task ExportHeightmapPngsAsync(
        EsmRecordScanResult esmRecords,
        string extractEsm,
        IReadOnlyDictionary<uint, string>? worldspaceNames = null)
    {
        var hasStandaloneHeightmaps = esmRecords.Heightmaps.Count > 0;
        var hasLandHeightmaps = esmRecords.LandRecords.Any(l => l.Heightmap != null);
        var hasLandVisuals = esmRecords.LandRecords.Any(l =>
            l.VisualData?.HasAny == true || l.RuntimeTerrainMesh?.HasColors == true);

        if (!hasStandaloneHeightmaps && !hasLandHeightmaps && !hasLandVisuals)
        {
            return;
        }

        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[blue]Exporting heightmap PNG images...[/]");
        var heightmapsDir = Path.Combine(extractEsm, "heightmaps");
        var standaloneHeightmaps = esmRecords.Heightmaps;
        var heightmapExportService = new HeightmapExportService();

        if (hasStandaloneHeightmaps)
        {
            var standaloneMatches = StandaloneHeightmapResolver.Resolve(
                esmRecords.Heightmaps,
                esmRecords.LandRecords);
            StandaloneHeightmapResolver.WriteCsv(
                Path.Combine(heightmapsDir, "standalone_heightmap_diagnostics.csv"),
                standaloneMatches,
                worldspaceNames);
            standaloneHeightmaps = standaloneMatches
                .Where(row => row.Status != StandaloneHeightmapStatus.ExactLandMatch)
                .Select(row => row.Heightmap)
                .ToList();

            await heightmapExportService.ExportStandaloneHeightmapsAsync(
                standaloneHeightmaps, esmRecords.CellGrids, heightmapsDir, false);
            var resolvedCount = esmRecords.Heightmaps.Count - standaloneHeightmaps.Count;
            AnsiConsole.MarkupLine(
                $"[green]Standalone heightmaps exported:[/] {standaloneHeightmaps.Count} unresolved image" +
                $"{(standaloneHeightmaps.Count == 1 ? "" : "s")} to {heightmapsDir} " +
                $"({resolvedCount} exact LAND duplicate{(resolvedCount == 1 ? "" : "s")} resolved)");
        }

        // Export LAND record heightmaps as PNGs (includes runtime-synthesized heightmaps)
        if (hasLandHeightmaps)
        {
            await heightmapExportService.ExportLandRecordsAsync(
                esmRecords.LandRecords,
                heightmapsDir,
                false,
                worldspaceNames);
            var landHeightmapCount = esmRecords.LandRecords.Count(l => l.Heightmap != null);
            AnsiConsole.MarkupLine(
                $"[green]LAND heightmaps exported:[/] {landHeightmapCount} images to {heightmapsDir}");
        }

        if (hasLandVisuals)
        {
            await heightmapExportService.ExportLandVisualsAsync(
                esmRecords.LandRecords,
                heightmapsDir,
                worldspaceNames);
            AnsiConsole.MarkupLine(
                $"[green]LAND visual verification exported:[/] {Path.Combine(heightmapsDir, "land_visuals")}");
        }

        // Export a composite worldmap if we have correlated heightmaps
        if (esmRecords.CellGrids.Count <= 0 && esmRecords.LandRecords.Count <= 0)
        {
            return;
        }

        var worldspaceCompositePaths = await heightmapExportService.ExportWorldspaceCompositeWorldmapsAsync(
            standaloneHeightmaps,
            esmRecords.CellGrids,
            esmRecords.LandRecords,
            heightmapsDir,
            false,
            worldspaceNames);

        if (worldspaceCompositePaths.Count > 0)
        {
            var worldspaceGroupCount = worldspaceCompositePaths.Count / 2;
            AnsiConsole.MarkupLine(
                $"[green]Worldspace composite maps:[/] {Path.Combine(heightmapsDir, "worldspaces")} " +
                $"({worldspaceGroupCount} group{(worldspaceGroupCount == 1 ? "" : "s")})");
        }
        else
        {
            AnsiConsole.MarkupLine("[yellow]Worldspace composite maps:[/] not generated (no correlated heightmaps)");
        }
    }

    internal static Task ExtractRuntimeMeshesAsync(
        string outputDir, AnalysisResult result, RecordCollection? semanticResult = null)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[blue]Exporting runtime NIF geometry...[/]");

        var meshes = result.RuntimeMeshes;
        var sceneGraph = result.SceneGraphMap ?? new Dictionary<long, SceneGraphInfo>();

        if (meshes == null || meshes.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No runtime meshes found in analysis results.[/]");
            return Task.CompletedTask;
        }

        // Build model name → EditorID reverse index if semantic data available
        var modelNameIndex = semanticResult != null
            ? AssetNameResolver.BuildModelNameIndex(semanticResult)
            : null;
        if (modelNameIndex is { Count: > 0 })
        {
            AnsiConsole.MarkupLine($"  Model→EditorID index: {modelNameIndex.Count} entries");
        }

        Directory.CreateDirectory(outputDir);

        // Classify: 3D meshes have normals (lit geometry), UI meshes don't (text, HUD)
        var meshes3D = meshes.Where(m => m.Is3D).ToList();
        var meshesUI = meshes.Where(m => !m.Is3D).ToList();

        var combinedPath = Path.Combine(outputDir, "meshes_3d_combined.glb");
        if (meshes3D.Count > 0)
        {
            MeshGlbExporter.ExportMultiple(meshes3D, combinedPath, sceneGraph, modelNameIndex);
        }

        ExportMeshSubdirectory(meshes3D, Path.Combine(outputDir, "3d"), sceneGraph, modelNameIndex);
        ExportMeshSubdirectory(meshesUI, Path.Combine(outputDir, "ui"), sceneGraph, modelNameIndex);

        // Export summary CSV (all meshes with category + scene graph columns)
        var summaryPath = Path.Combine(outputDir, "mesh_summary.csv");
        ExportMeshSummary(meshes, sceneGraph, summaryPath);

        // Statistics
        var totalTriangles = meshes.Sum(m => m.TriangleCount);
        var totalVertices = meshes.Sum(m => m.VertexCount);
        var triShapes = meshes.Count(m => m.Type == MeshType.TriShape);
        var triStrips = meshes.Count(m => m.Type == MeshType.TriStrips);

        AnsiConsole.MarkupLine($"[green]Exported {meshes.Count} meshes[/] " +
                               $"({meshes3D.Count} 3D, {meshesUI.Count} UI)");
        AnsiConsole.MarkupLine($"  {totalVertices:N0} vertices, {totalTriangles:N0} triangles");
        AnsiConsole.MarkupLine($"  Types: {triShapes} TriShape, {triStrips} TriStrips");
        if (meshes3D.Count > 0)
        {
            AnsiConsole.MarkupLine($"  3D combined: {combinedPath} ({meshes3D.Count} objects)");
        }

        AnsiConsole.MarkupLine($"  3D individual: {Path.Combine(outputDir, "3d")}/");
        AnsiConsole.MarkupLine($"  UI individual: {Path.Combine(outputDir, "ui")}/");
        AnsiConsole.MarkupLine($"  Summary CSV: {summaryPath}");
        return Task.CompletedTask;
    }

    internal static Task ExtractRuntimeTexturesAsync(
        string outputDir, AnalysisResult result)
    {
        AnsiConsole.WriteLine();
        AnsiConsole.MarkupLine("[blue]Exporting runtime textures...[/]");

        var textures = result.RuntimeTextures;

        if (textures == null || textures.Count == 0)
        {
            AnsiConsole.MarkupLine("[yellow]No runtime textures found in analysis results.[/]");
            AnsiConsole.MarkupLine("  (Most Xbox 360 textures are in GPU memory not captured in minidumps.)");
            return Task.CompletedTask;
        }

        Directory.CreateDirectory(outputDir);

        var named = textures.Count(t => t.Filename != null);
        if (named > 0)
        {
            AnsiConsole.MarkupLine($"  Resolved {named}/{textures.Count} texture filenames via NiSourceTexture");
        }

        // Export DDS files and summary
        DdsExporter.ExportAll(textures, outputDir);

        // Statistics
        var compressed = textures.Count(t => t.IsCompressed);
        var totalBytes = textures.Sum(t => (long)t.DataSize);
        var formats = textures.GroupBy(t => t.Format)
            .Select(g => $"{g.Count()} {g.Key}")
            .ToArray();

        AnsiConsole.MarkupLine($"[green]Exported {textures.Count} textures[/] " +
                               $"({compressed} compressed, {textures.Count - compressed} uncompressed)");
        AnsiConsole.MarkupLine($"  Total data: {totalBytes:N0} bytes");
        AnsiConsole.MarkupLine($"  Formats: {string.Join(", ", formats)}");
        AnsiConsole.MarkupLine($"  Output: {outputDir}/");
        AnsiConsole.MarkupLine($"  Summary CSV: {Path.Combine(outputDir, "texture_summary.csv")}");
        return Task.CompletedTask;
    }

    internal static RuntimeStringReportData? ExtractRuntimeStringData(
        AnalysisResult result,
        MemoryMappedViewAccessor accessor,
        AnalysisStages? stages = null)
    {
        if (result.MinidumpInfo == null)
        {
            return null;
        }

        try
        {
            AnsiConsole.MarkupLine("[blue]Extracting string pool data...[/]");
            return RuntimeStringReportHelper.Extract(result, accessor, stages: stages);
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLine($"[yellow]Warning:[/] String pool extraction failed: {ex.Message}");
            if (stages != null) throw;
            return null;
        }
    }

    /// <summary>
    ///     Extract string pool data from the memory dump using coverage analysis.
    ///     Returns null if the dump doesn't have minidump info (required for coverage).
    /// </summary>
    internal static StringPoolSummary? ExtractStringPool(
        AnalysisResult result, MemoryMappedViewAccessor accessor, AnalysisStages? stages = null)
    {
        return ExtractRuntimeStringData(result, accessor, stages)?.StringPool;
    }

    private static void ExportMeshSubdirectory(
        List<ExtractedMesh> meshes, string dir,
        Dictionary<long, SceneGraphInfo> sceneGraph,
        Dictionary<string, string>? modelNameIndex = null)
    {
        if (meshes.Count == 0)
        {
            return;
        }

        Directory.CreateDirectory(dir);
        for (var i = 0; i < meshes.Count; i++)
        {
            var mesh = meshes[i];
            var name = AssetNameResolver.ResolveMeshName(mesh, i, sceneGraph, modelNameIndex);
            MeshGlbExporter.Export(mesh, Path.Combine(dir, $"{name}.glb"), name);
        }
    }

    private static void ExportMeshSummary(
        List<ExtractedMesh> meshes,
        Dictionary<long, SceneGraphInfo> sceneGraph,
        string outputPath)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Index,Offset,Type,Category,Vertices,Triangles,HasNormals,HasUVs,HasColors," +
                      "BoundCenterX,BoundCenterY,BoundCenterZ,BoundRadius," +
                      "NodeName,ModelName,SceneGraphPath,RootNodeVA");

        for (var i = 0; i < meshes.Count; i++)
        {
            var m = meshes[i];
            var category = m.Is3D ? "3D" : "UI";
            sceneGraph.TryGetValue(m.SourceOffset, out var info);

            sb.AppendLine(CultureInfo.InvariantCulture,
                $"{i},0x{m.SourceOffset:X},{m.Type},{category},{m.VertexCount},{m.TriangleCount}," +
                $"{(m.Normals != null ? "Yes" : "No")},{(m.UVs != null ? "Yes" : "No")}," +
                $"{(m.VertexColors != null ? "Yes" : "No")}," +
                $"{m.BoundCenterX:F2},{m.BoundCenterY:F2},{m.BoundCenterZ:F2},{m.BoundRadius:F2}," +
                $"{CliHelpers.CsvEscape(info?.NodeName)},{CliHelpers.CsvEscape(info?.ModelName)}," +
                $"{CliHelpers.CsvEscape(info?.FullPath)},{(info != null ? $"0x{info.RootNodeVa:X}" : "")}");
        }

        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir))
        {
            Directory.CreateDirectory(dir);
        }

        File.WriteAllText(outputPath, sb.ToString());
    }
}
