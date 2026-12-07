using BethesdaMultitool.Core.Diagnostics;
using BethesdaMultitool.Core.Formats.Esm.Models;
using BethesdaMultitool.Core.Formats.Esm.Models.World;
using BethesdaMultitool.Core.Formats.Esm.Terrain;

namespace BethesdaMultitool.Core.Formats.Esm.Records;

/// <summary>
///     Identifies terrain meshes among geometry-scanned results and converts them
///     to LAND records with derived cell coordinates for heightmap rendering.
///     Terrain meshes are 33×33 vertex grids (1089 vertices) spanning ~4096 world units
///     per cell. Cell coordinates are derived from vertex XY positions.
/// </summary>
internal static class TerrainMeshIdentifier
{
    private const int TerrainVertexCount = RuntimeTerrainMesh.VertexCount; // 1089
    private const float CellWorldSize = TerrainConstants.LandCellWorldSize;

    /// <summary>
    ///     Find terrain meshes among geometry-scanned results and create synthetic LAND records.
    ///     Fills a unique mapped LAND missing heights, or returns new LAND records for previously unmapped grids.
    /// </summary>
    public static List<ExtractedLandRecord> IdentifyTerrainMeshes(
        List<ExtractedMesh>? meshes,
        EsmRecordScanResult esmRecords)
    {
        if (meshes == null || meshes.Count == 0)
        {
            return [];
        }

        var log = Logger.Instance;

        var mapped = esmRecords.LandRecords.Select((land, index) => (land, index))
            .Where(entry => entry.land.BestCellX.HasValue && entry.land.BestCellY.HasValue)
            .ToLookup(entry => (entry.land.BestCellX!.Value, entry.land.BestCellY!.Value));
        var missingHeights = new Dictionary<int, ExtractedLandRecord?>();
        var syntheticCells = new HashSet<(int, int)>();

        var results = new List<ExtractedLandRecord>();
        var candidateCount = 0;
        var duplicateCount = 0;

        foreach (var mesh in meshes)
        {
            if (mesh.VertexCount != TerrainVertexCount)
            {
                continue;
            }

            candidateCount++;

            // Convert ExtractedMesh → RuntimeTerrainMesh
            var terrainMesh = new RuntimeTerrainMesh
            {
                Vertices = mesh.Vertices,
                Normals = mesh.Normals,
                Colors = mesh.VertexColors,
                VertexDataOffset = mesh.VertexDataFileOffset > 0 ? mesh.VertexDataFileOffset : mesh.SourceOffset
            };

            var reconstruction = RuntimeTerrainGridReconstructionService.Reconstruct(terrainMesh);
            if (reconstruction == null)
            {
                continue;
            }

            // Derive cell coordinates from the reconstructed terrain bounds.
            var cellX = (int)Math.Floor(reconstruction.MinX / CellWorldSize);
            var cellY = (int)Math.Floor(reconstruction.MinY / CellWorldSize);

            var cell = (cellX, cellY);
            int? existingIndex = null;
            if (mapped.Contains(cell))
            {
                // XY alone cannot distinguish overlapping worldspaces or competing captured surfaces.
                var lands = mapped[cell];
                var (land, index) = lands.First();
                if (lands.Skip(1).Any() || land.Heightmap is not null || land.RuntimeTerrainMesh is not null)
                    continue;
                if (missingHeights.TryGetValue(index, out var prior))
                {
                    if (prior?.RuntimeTerrainMesh?.VertexDataOffset != terrainMesh.VertexDataOffset)
                        missingHeights[index] = null;
                    continue;
                }
                existingIndex = index;
            }
            else if (!syntheticCells.Add(cell))
            {
                duplicateCount++;
                continue;
            }

            // Diagnose quality before sanitization
            var preDiag = RuntimeTerrainDiagnosticService.DiagnoseQuality(terrainMesh, cellX, cellY);

            // Sanitize vertices
            var sanitized = RuntimeTerrainSanitizationService.Sanitize(terrainMesh);

            // Synthesize heightmap from sanitized mesh
            var baseHeight = existingIndex is { } i ? esmRecords.LandRecords[i].RuntimeBaseHeight : null;
            var heightmap = RuntimeTerrainHeightmapEncoder.Encode(sanitized, baseHeight ?? 0f);

            if (existingIndex is { } indexToFill)
            {
                missingHeights[indexToFill] = esmRecords.LandRecords[indexToFill] with
                {
                    RuntimeTerrainMesh = sanitized,
                    PreSanitizationDiagnostic = preDiag,
                    Heightmap = heightmap
                };
                continue;
            }
            results.Add(new ExtractedLandRecord
            {
                Header = new DetectedMainRecord("LAND", 0, 0, 0, mesh.SourceOffset, true),
                RuntimeCellX = cellX,
                RuntimeCellY = cellY,
                RuntimeTerrainMesh = sanitized,
                PreSanitizationDiagnostic = preDiag,
                Heightmap = heightmap
            });
        }

        foreach (var (index, replacement) in missingHeights)
            if (replacement is not null) esmRecords.LandRecords[index] = replacement;

        if (candidateCount > 0)
        {
            log.Info("Terrain mesh identifier: {0} meshes with 1089 vertices → {1} terrain cells " +
                     "({2} duplicates skipped)", candidateCount, results.Count, duplicateCount);
        }

        return results;
    }
}
