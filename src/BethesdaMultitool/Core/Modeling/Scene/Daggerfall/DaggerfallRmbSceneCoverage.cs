using System.Globalization;
using Slfx77.Multitool.Core.Assets;
using Slfx77.Multitool.Core.Models.Sources;

namespace BethesdaMultitool.Core.Modeling.Scene.Daggerfall;

/// <summary>
///     The source census of an RMB exterior scene (cut-2 SCENE-3D plan, slice S4): every structure of each RMB record the
///     scene reads, walked by the record's own counts and declared sizes, and for a location every cell of its layout, each
///     classified once.
/// </summary>
/// <remarks>
///     <para>
///         A block's elements: <c>header</c> (the three counts, the declared sizes and the block name that drive the walk)
///         and <c>positions</c> (the sub-block positions the placements use) are Typed; <c>ground</c> is Typed when the
///         scene's ground document draws the block's tiles (or the block has no drawable tile) and NativeOnly with the reason
///         otherwise; <c>scenery</c> is Typed when every scenery flat the grid names is placed and NativeOnly otherwise;
///         <c>buildings</c>, <c>section2</c>, <c>automap</c> and <c>names</c> are NativeOnly (kept in the block row). Per
///         sub-block i, <c>sub:i/exterior</c> (its set header) is Typed; each exterior model <c>sub:i/model:k</c> and each
///         exterior flat <c>sub:i/flat:k</c> is Typed when placed and NativeOnly otherwise, with its reason (an editor marker
///         kept in the markers row, a skipped texture word or an unresolved sprite,
///         <see cref="DaggerfallRmbSceneNativeState.Reason" />); its section-3, people and door records (none on retail) and
///         its whole <c>sub:i/interior</c> set are NativeOnly; a <c>sub:i/trailing</c> byte is NativeOnly. The block's own
///         <c>misc/model:k</c> and <c>misc/flat:k</c> are Typed when placed (a person flat too since B12, drawn as the
///         person object FALL.EXE makes of it), NativeOnly otherwise (a marker, a skipped texture word, a person whose
///         texture word is skipped, or an unresolved sprite). Nothing is Dropped.
///     </para>
///     <para>
///         A location adds every <c>cell:&lt;k&gt;</c> (Typed when its block is placed, NativeOnly with the block's reason
///         otherwise) and each distinct resolved block's elements once, prefixed <c>block:&lt;name&gt;/</c>.
///     </para>
/// </remarks>
internal static class DaggerfallRmbSceneCoverage
{
    /// <summary>The census evidence of a block read alone.</summary>
    public const string BlockCensusEvidence =
        "every structure of the RMB record walked by its own counts and declared sizes: the FLD header's counts, sizes " +
        "and name, the sub-block positions, the building records, the unknown words, the ground and scenery grids, the " +
        "automap and the names; per sub-block its exterior set header, models, flats, section-3, people and door " +
        "records, its interior set and any trailing byte; and the block's own models and flats";

    /// <summary>The census evidence of a location.</summary>
    public const string LocationCensusEvidence =
        "every cell of the location layout and, once per distinct resolved block, every structure of its RMB record " +
        "walked by its own counts and declared sizes, prefixed block:<name>/";

    private const string BlockRow = "kept in " + DaggerfallRmbSceneNativeState.BlockKind;

    /// <summary>The census of a block read alone.</summary>
    /// <param name="reference">The block occurrence.</param>
    /// <param name="resolved">The block with its resolutions.</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage BuildBlock(AssetReference reference, DaggerfallRmbSceneResolvedBlock resolved,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(resolved);
        var census = new Census();
        AddBlock(census, string.Empty, resolved, cancellationToken);
        return census.Build(reference, BlockCensusEvidence, cancellationToken);
    }

    /// <summary>The census of a location.</summary>
    /// <param name="reference">The occurrence the location was read for.</param>
    /// <param name="layout">The layout.</param>
    /// <param name="blocks">The layout as the scene resolved it.</param>
    /// <param name="resolved">Every placed block with its resolutions.</param>
    /// <param name="cancellationToken">Cancels the census.</param>
    /// <returns>The coverage.</returns>
    public static ModelSourceCoverage BuildLocation(AssetReference reference, DaggerfallRmbSceneLayout layout,
        DaggerfallRmbSceneLocationBlocks blocks, IReadOnlyList<DaggerfallRmbSceneResolvedBlock> resolved,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(reference);
        ArgumentNullException.ThrowIfNull(layout);
        ArgumentNullException.ThrowIfNull(blocks);
        ArgumentNullException.ThrowIfNull(resolved);
        var census = new Census();
        for (var index = 0; index < layout.Cells.Count; index++)
        {
            var resolution = blocks.Cells[index];
            census.Add("cell:" + index.ToString(CultureInfo.InvariantCulture), "rmb:cell", resolution.IsResolved
                ? null
                : resolution.Reason + ": kept in " + DaggerfallRmbSceneNativeState.LocationKind);
        }

        var seen = new HashSet<DaggerfallRmbSceneBlock>(ReferenceEqualityComparer.Instance);
        foreach (var block in resolved)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (seen.Add(block.Placed.Block))
            {
                AddBlock(census, "block:" + block.Placed.Block.Name + "/", block, cancellationToken);
            }
        }

        return census.Build(reference, LocationCensusEvidence, cancellationToken);
    }

    /// <summary>Adds one block's elements (see the type remarks).</summary>
    private static void AddBlock(Census census, string prefix, DaggerfallRmbSceneResolvedBlock resolved,
        CancellationToken cancellationToken)
    {
        var block = resolved.Placed.Block;
        census.Add(prefix + "header", "rmb:header", null);
        census.Add(prefix + "positions", "rmb:positions", null);
        census.Add(prefix + "buildings", "rmb:buildings", "the building records (type, quality, faction): " + BlockRow);
        census.Add(prefix + "section2", "rmb:section2", "32 undecoded words: " + BlockRow);
        var drawable = DaggerfallRmbSceneGround.DrawnTileCount(block.Block, resolved.Placed.GroundShifted) > 0;
        census.Add(prefix + "ground", "rmb:ground", resolved.GroundDrawn || !drawable
            ? null
            : "the 16 x 16 ground tile grid (" + DaggerfallRmbSceneGround.GeometryRuleId + "), not drawn: " +
              (resolved.GroundReason ?? "its ground set does not resolve") + "; " + BlockRow);
        var unplaced = resolved.Scenery.Where(static scenery => !scenery.Sprite.IsResolved).ToList();
        census.Add(prefix + "scenery", "rmb:scenery", unplaced.Count == 0
            ? null
            : string.Create(CultureInfo.InvariantCulture,
                $"{unplaced.Count} scenery flat(s) of the 16 x 16 scenery grid ({DaggerfallRmbSceneGround.SceneryRuleId}) " +
                $"resolve to nothing ({unplaced[0].Sprite.Reason}): kept in {DaggerfallRmbSceneNativeState.SceneryKind}"));
        census.Add(prefix + "automap", "rmb:automap", "the 64 x 64 automap (its SHA-256): " + BlockRow);
        census.Add(prefix + "names", "rmb:names", "the 32 other names: " + BlockRow);
        foreach (var sub in block.Block.SubRecords)
        {
            var at = prefix + DaggerfallRmbSceneObject.SubBlockPrefix + sub.Index.ToString(CultureInfo.InvariantCulture) + "/";
            census.Add(at + "exterior", "rmb:exterior", null);
            var set = sub.Exterior;
            if (set.Section3.Count + set.People.Count + set.Doors.Count > 0)
            {
                census.Add(at + "exterior-records", "rmb:exterior-records",
                    "the exterior set's section-3, people and door records (none on retail): " + BlockRow);
            }

            census.Add(at + "interior", "rmb:interior",
                "the interior object set (" + DaggerfallRmbSceneFormat.ExteriorRule.Id + "): " + BlockRow);
            if (sub.TrailingByte is not null)
            {
                census.Add(at + "trailing", "rmb:trailing", "the byte after the interior set: " + BlockRow);
            }
        }

        foreach (var entry in block.Objects)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var kind = entry.IsModel ? "rmb:model" : "rmb:flat";
            census.Add(prefix + entry.LocalIdentity, kind, resolved.IsPlaced(entry.Ordinal) ? null : Reason(resolved, entry));
        }
    }

    /// <summary>Why an object is not placed.</summary>
    private static string Reason(DaggerfallRmbSceneResolvedBlock resolved, DaggerfallRmbSceneObject entry)
    {
        if (entry.IsModel)
        {
            return (resolved.Meshes[entry.Ordinal]?.Reason ?? "a model that is not placed") + "; kept in " +
                   DaggerfallRmbSceneNativeState.PlacementsKind;
        }

        var reason = resolved.FlatPlans[entry.Ordinal] is { } plan
            ? DaggerfallRmbSceneNativeState.Reason(plan, resolved.Flats[entry.Ordinal])
            : "a flat that is not placed";
        return reason + "; kept in " + DaggerfallRmbSceneNativeState.FlatsKind;
    }

    /// <summary>The census under construction: unique identities in first-seen order, Typed winning over NativeOnly.</summary>
    private sealed class Census
    {
        private readonly Dictionary<string, int> _index = new(StringComparer.Ordinal);
        private readonly List<(string Identity, string Kind, string? Reason)> _rows = [];

        /// <summary>Adds an element, or upgrades a repeated one to Typed (a null reason).</summary>
        /// <param name="identity">The element identity.</param>
        /// <param name="kind">The element kind.</param>
        /// <param name="nativeReason">The NativeOnly reason, or null for Typed.</param>
        public void Add(string identity, string kind, string? nativeReason)
        {
            if (_index.TryGetValue(identity, out var at))
            {
                if (nativeReason is null)
                {
                    _rows[at] = (identity, kind, null);
                }

                return;
            }

            _index.Add(identity, _rows.Count);
            _rows.Add((identity, kind, nativeReason));
        }

        /// <summary>Builds the coverage.</summary>
        public ModelSourceCoverage Build(AssetReference reference, string evidence, CancellationToken cancellationToken)
        {
            var elements = _rows.Select(static row => new ModelSourceElement(row.Identity, row.Kind)).ToList();
            var classifications = _rows.Select(static row => row.Reason is null
                ? new ModelSourceClassification(row.Identity, ModelSourceCoverageKind.Typed)
                : new ModelSourceClassification(row.Identity, ModelSourceCoverageKind.NativeOnly, row.Reason)).ToList();
            return new ModelSourceCoverage(reference, evidence, elements, classifications, cancellationToken);
        }
    }
}
