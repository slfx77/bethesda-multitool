using System.Globalization;
using BethesdaMultitool.Core.Formats.BrotherhoodOfSteel;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.BrotherhoodOfSteel;

/// <summary>
///     The collision layer's share of the level census (BoS level plan, slice S7), added to the S4/S5/S9 census only when
///     the level has a ground record.
/// </summary>
/// <remarks>
///     Added: every ground record (<c>ground:&lt;index&gt;</c>), Typed when the collision layer draws it, NativeOnly with
///     the reason otherwise. Re-classified: a ground patch region becomes Typed when a drawn record places its mesh; the
///     ground record table Typed when any record is drawn; the cell lists and the cell table stay NativeOnly with the
///     reason that they are the point query's grid, not geometry (the layer draws every record whole; the ground row keeps
///     them). Everything else keeps its classification. Measured: the largest ground census, LAB_2B's 2,850 records,
///     brings that level to 13,038 census elements (Shared admits 65,536 per source).
/// </remarks>
internal static class BosLevelSceneGroundCoverage
{
    /// <summary>The evidence appended to the census evidence.</summary>
    public const string CensusEvidence = "; every ground record (ground:<index>, spec 12)";

    private const string GroundRow = "kept in " + BosLevelSceneGroundNativeState.GroundKind;
    private const string RecordsRow = "kept in " + BosLevelSceneGroundNativeState.RecordsKind;

    /// <summary>The census with the collision layer's share (see the type remarks), or the census unchanged.</summary>
    /// <param name="coverage">The census so far.</param>
    /// <param name="ground">The collision layer's build.</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage Extend(ModelSourceCoverage coverage, BosLevelSceneGroundResult ground,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(coverage);
        ArgumentNullException.ThrowIfNull(ground);
        if (ground.IsEmpty)
        {
            return coverage;
        }

        var patches = ground.Patches.ToDictionary(static patch => patch.Patch.Offset);
        var anyDrawn = ground.Drawn.Any();
        var elements = new List<ModelSourceElement>(coverage.Elements);
        var rows = new List<ModelSourceClassification>(coverage.Classifications.Count + ground.Records.Count);
        foreach (var row in coverage.Classifications)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows.Add(Reclassify(row, patches, anyDrawn) ?? row);
        }

        var seen = new HashSet<string>(elements.Select(static element => element.Identity), StringComparer.Ordinal);
        foreach (var record in ground.Records)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var identity = BosLevelSceneGround.RecordName(record.Record.Index);
            if (!seen.Add(identity))
            {
                continue;
            }

            elements.Add(new ModelSourceElement(identity, "ground record"));
            rows.Add(record.IsDrawn
                ? new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed)
                : new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly,
                    "not drawn (" + record.Reason + "); " + RecordsRow));
        }

        return new ModelSourceCoverage(coverage.Source, coverage.CensusEvidence + CensusEvidence, elements, rows,
            cancellationToken);
    }

    /// <summary>A ground region's new classification, or null for a row this census leaves as it is.</summary>
    private static ModelSourceClassification? Reclassify(ModelSourceClassification row,
        Dictionary<int, BosLevelSceneGroundPatch> patches, bool anyDrawn)
    {
        var identity = row.ElementIdentity;
        if (TryStart(identity, BosWorldRegionKind.GroundPatch, out var start))
        {
            if (patches.TryGetValue(start, out var patch) && patch.Mesh is not null && patch.DrawnBy > 0)
            {
                return new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed);
            }

            var why = patch?.Problem ?? (patch is { Patch.Width: 0 } or { Patch.Height: 0 }
                ? "an empty patch"
                : "placed by no drawn record");
            return new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly,
                "a ground patch the collision layer does not draw (" + why + "); " + GroundRow);
        }

        if (TryStart(identity, BosWorldRegionKind.GroundRecords, out _))
        {
            return anyDrawn
                ? new ModelSourceClassification(identity, ModelSourceCoverageKind.Typed)
                : new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly,
                    "no ground record is drawn; " + RecordsRow);
        }

        if (TryStart(identity, BosWorldRegionKind.GroundCellList, out _) ||
            TryStart(identity, BosWorldRegionKind.GroundCellTable, out _))
        {
            return new ModelSourceClassification(identity, ModelSourceCoverageKind.NativeOnly,
                "the point query's ground cell grid (spec 12): the collision layer draws every record whole, so the " +
                "grid is not geometry; " + GroundRow + " (cellLists), and the point query reads it");
        }

        return null;
    }

    /// <summary>Parses <c>world:&lt;kind&gt;@&lt;start&gt;</c> (the S4 census's region identity) for one kind.</summary>
    private static bool TryStart(string identity, BosWorldRegionKind kind, out int start)
    {
        var prefix = "world:" + kind + "@";
        start = 0;
        return identity.StartsWith(prefix, StringComparison.Ordinal) &&
               int.TryParse(identity.AsSpan(prefix.Length), NumberStyles.None, CultureInfo.InvariantCulture,
                   out start);
    }
}
