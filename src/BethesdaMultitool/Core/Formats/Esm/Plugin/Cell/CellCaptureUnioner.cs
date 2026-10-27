using BethesdaMultitool.Core.Formats.Esm.Models.Records.World;
using BethesdaMultitool.Core.Formats.Esm.Models.World;

namespace BethesdaMultitool.Core.Formats.Esm.Plugin.Cell;

internal sealed record CellCaptureUnionResult(
    IReadOnlyList<CellRecord> Cells,
    int TotalUnionedPlacements,
    int CellGroupsWithMerges,
    IReadOnlyList<CellCaptureUnionDiagnostic> Diagnostics);

internal sealed record CellCaptureUnionDiagnostic(
    string CellKey,
    uint PrimaryFormId,
    int CaptureCount,
    int PrimaryPlacementCount,
    int UnionPlacementCount,
    int AddedPlacementCount);

/// <summary>
///     Unions repeated parser captures of the same logical cell into one placement list.
/// </summary>
internal static class CellCaptureUnioner
{
    /// <summary>
    ///     Merges repeated captures of the same logical cell into a single record with a unioned
    ///     placement list, returning the unioned cells plus merge diagnostics.
    /// </summary>
    public static CellCaptureUnionResult Union(IReadOnlyList<CellRecord> cells)
    {
        var groups = new Dictionary<string, List<CellRecord>>(StringComparer.Ordinal);
        var orderedKeys = new List<string>();
        foreach (var cell in cells)
        {
            var key = ComputeCellIdentityKey(cell);
            if (!groups.TryGetValue(key, out var list))
            {
                list = [];
                groups[key] = list;
                orderedKeys.Add(key);
            }

            list.Add(cell);
        }

        var merged = new List<CellRecord>(orderedKeys.Count);
        var diagnostics = new List<CellCaptureUnionDiagnostic>();
        var totalUnioned = 0;
        var totalGroupsWithMerges = 0;
        foreach (var key in orderedKeys)
        {
            var captures = groups[key];
            if (captures.Count == 1)
            {
                merged.Add(captures[0]);
                continue;
            }

            var primary = MergeCellMetadata(captures);
            var seen = new HashSet<uint>(primary.PlacedObjects.Count);
            var unionList = new List<PlacedReference>(primary.PlacedObjects.Count);
            foreach (var capture in captures)
            {
                foreach (var placed in capture.PlacedObjects)
                {
                    if (seen.Add(placed.FormId))
                    {
                        unionList.Add(placed);
                    }
                }
            }

            var added = unionList.Count - primary.PlacedObjects.Count;
            if (added > 0)
            {
                totalUnioned += added;
                totalGroupsWithMerges++;
                diagnostics.Add(new CellCaptureUnionDiagnostic(
                    key,
                    primary.FormId,
                    captures.Count,
                    primary.PlacedObjects.Count,
                    unionList.Count,
                    added));
            }

            merged.Add(primary with { PlacedObjects = unionList });
        }

        return new CellCaptureUnionResult(merged, totalUnioned, totalGroupsWithMerges, diagnostics);
    }

    private static CellRecord MergeCellMetadata(List<CellRecord> captures)
    {
        var primary = captures[0];
        var gridSource = captures.FirstOrDefault(c => c.GridX.HasValue && c.GridY.HasValue);
        var worldspaceSource = captures.FirstOrDefault(c => c.WorldspaceFormId is > 0);

        return primary with
        {
            EditorId = primary.EditorId ??
                       captures.Select(c => c.EditorId).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)),
            FullName = primary.FullName ??
                       captures.Select(c => c.FullName).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)),
            GridX = primary.GridX ?? gridSource?.GridX,
            GridY = primary.GridY ?? gridSource?.GridY,
            WorldspaceFormId = primary.WorldspaceFormId ?? worldspaceSource?.WorldspaceFormId,
            WorldspaceAssignmentSource =
            primary.WorldspaceAssignmentSource ?? worldspaceSource?.WorldspaceAssignmentSource,
            CandidateWorldspaceFormIds = MergeDistinct(captures.SelectMany(c => c.CandidateWorldspaceFormIds)),
            Flags = primary.Flags != 0 ? primary.Flags : captures.Select(c => c.Flags).FirstOrDefault(f => f != 0),
            WaterHeight = primary.WaterHeight ?? captures.Select(c => c.WaterHeight).FirstOrDefault(v => v.HasValue),
            AutoWaterLoaded = primary.AutoWaterLoaded ??
                              captures.Select(c => c.AutoWaterLoaded).FirstOrDefault(v => v.HasValue),
            EncounterZoneFormId = primary.EncounterZoneFormId ??
                                  captures.Select(c => c.EncounterZoneFormId).FirstOrDefault(v => v is > 0),
            MusicTypeFormId = primary.MusicTypeFormId ??
                              captures.Select(c => c.MusicTypeFormId).FirstOrDefault(v => v is > 0),
            AcousticSpaceFormId = primary.AcousticSpaceFormId ??
                                  captures.Select(c => c.AcousticSpaceFormId).FirstOrDefault(v => v is > 0),
            ImageSpaceFormId = primary.ImageSpaceFormId ??
                               captures.Select(c => c.ImageSpaceFormId).FirstOrDefault(v => v is > 0),
            ClimateFormId = primary.ClimateFormId ??
                            captures.Select(c => c.ClimateFormId).FirstOrDefault(v => v is > 0),
            LightingTemplateFormId = primary.LightingTemplateFormId ??
                                     captures.Select(c => c.LightingTemplateFormId).FirstOrDefault(v => v is > 0),
            LightingTemplateInheritanceFlags = primary.LightingTemplateInheritanceFlags ??
                                               captures.Select(c => c.LightingTemplateInheritanceFlags)
                                                   .FirstOrDefault(v => v.HasValue),
            LightingData = primary.LightingData ??
                           captures.Select(c => c.LightingData).FirstOrDefault(v => v is { Count: > 0 }),
            RadiationRegionFormIds = MergeDistinct(captures.SelectMany(c => c.RadiationRegionFormIds)),
            LinkedCellFormIds = MergeDistinct(captures.SelectMany(c => c.LinkedCellFormIds)),
            // CreateLandscape's flat plane is never taken from a capture (LandHeightmap.IsEngineDefault): a record's
            // heights win, and a plane stays only where the primary holds it and no capture holds heights.
            Heightmap = primary.Heightmap is { IsEngineDefault: false }
                ? primary.Heightmap
                : captures.Select(c => c.Heightmap).FirstOrDefault(v => v is { IsEngineDefault: false })
                  ?? primary.Heightmap,
            HasLandRecord = captures.Any(c => c.HasLandRecord),
            CapturedLandHeightmap = primary.CapturedLandHeightmap ??
                                    captures.Select(c => c.CapturedLandHeightmap)
                                        .FirstOrDefault(v => v is not null),
            LandVisualData = primary.LandVisualData ??
                             captures.Select(c => c.LandVisualData).FirstOrDefault(v => v is not null),
            // A WRLD PNAM bit 0 child cell keeps its own LAND beside the drawn one (CellRecord.OwnLandHeightmap);
            // union it like the drawn terrain so a primary that drew its parent's cannot hide a capture's own.
            OwnLandHeightmap = primary.OwnLandHeightmap ??
                               captures.Select(c => c.OwnLandHeightmap).FirstOrDefault(v => v is not null),
            OwnLandVisualData = primary.OwnLandVisualData ??
                                captures.Select(c => c.OwnLandVisualData).FirstOrDefault(v => v is not null),
            // XCLC byte 8 is record data the planner writes back (CellEncoder). HiddenLandQuadrants is a draw rule
            // the planner never reads, so it stays the primary's.
            LandHideFlags = primary.LandHideFlags ??
                            captures.Select(c => c.LandHideFlags).FirstOrDefault(v => v.HasValue),
            RuntimeTerrainMesh = primary.RuntimeTerrainMesh ??
                                 captures.Select(c => c.RuntimeTerrainMesh).FirstOrDefault(v => v is not null),
            HasPersistentObjects = captures.Any(c => c.HasPersistentObjects),
            IsVirtual = captures.Any(c => c.IsVirtual),
            IsPersistentCell = captures.Any(c => c.IsPersistentCell),
            IsUnresolvedBucket = captures.All(c => c.IsUnresolvedBucket),
            IsBigEndian = captures.Any(c => c.IsBigEndian)
        };
    }

    private static List<uint> MergeDistinct(IEnumerable<uint> values)
    {
        var seen = new HashSet<uint>();
        var merged = new List<uint>();
        foreach (var value in values)
        {
            if (value != 0 && seen.Add(value))
            {
                merged.Add(value);
            }
        }

        return merged;
    }

    /// <summary>
    ///     Stable identity key per logical cell. Cells with a real master-style FormID
    ///     are keyed by FormID. Virtual cells fall through to grid coords + worldspace.
    /// </summary>
    private static string ComputeCellIdentityKey(CellRecord cell)
    {
        if (cell.FormId != 0 && (cell.FormId & 0xFF000000u) != 0xFE000000u)
        {
            return $"FID:{cell.FormId:X8}";
        }

        if (cell.IsInterior)
        {
            return $"INT:{cell.EditorId ?? "(none)"}";
        }

        return $"EXT:{cell.WorldspaceFormId ?? 0:X8}:{cell.GridX ?? 0}:{cell.GridY ?? 0}";
    }
}
